using System.Numerics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Engine;

/// <summary>
/// The System tab's menus (docs/systems/menus.md#the-system-tab): its list (<c>WidgetOptionsMenu::MakeScrollList</c>, and the title's, <c>IntroMenu.MakeList</c>, <c>0x80043ae8</c>), the options
/// (<c>WidgetOptionsConfig</c>), the save and load screens (<c>WidgetContPakData</c>, <c>ControllerPakSliders</c>) and the name entry (<c>InputMenu</c>), with the title screen and the short pause that they're also in.
/// </summary>
/// <remarks>
/// Each is there twice: on the pause menu's paper, in the original's 320 × 240 frame, and in the title's off-white on a feathered black box of its own, which the short pause has too. The two come and go at paces of
/// their own, 60 and 20 of 255 a tick, so by two tracks (<see cref="Side"/>).
/// </remarks>
public static class SystemMenus
{
    public static readonly RecordId System = Menu("system"), Options = Menu("options"), Saves = Menu("saves"), Naming = Menu("naming"), Title = Menu("title"), ShortPause = Menu("short_pause");

    private const string Item = "item", Row = "row", Letter = "letter", Key = "key", Action = "action";

    // Before what's made with them.
    private static readonly Vector2 Middle = new(0.5f, 0.5f), Top = new(0.5f, 0);

    private static readonly Rgba White = new(255, 255, 255, 255), Red = new(130, 80, 80, 255), Brown = new(103, 70, 60, 255), Pale = new(225, 225, 225, 255), Dim = new(160, 160, 160, 255), Grey = new(100, 100, 100, 100);

    /// <summary>The name entry's greys, which the letter being chosen goes between, and the cursor over the keys.</summary>
    private static readonly Rgba DarkGrey = new(95, 95, 95, 255), LightGrey = new(230, 230, 230, 255);

    private static readonly RecordId Slim = RecordId.Decimal(RecordTypes.Font, 1), Box = Look("title_box"), Slot = Look("naming_slot"), SlotLit = Look("naming_slot_lit");

    /// <summary>One of the two ways that each of them is drawn.</summary>
    /// <param name="Name">What comes before its elements' names, and its looks'.</param>
    /// <param name="Fade">How long its pages take to come and go.</param>
    /// <param name="Ink">What it's written in.</param>
    private sealed record Side(string Name, bool IsBoxed, float Fade, Rgba Ink)
    {
        public RecordId Of(string look) => Look(IsBoxed ? "title_" + look : look);

        public MenuGate Here { get; } = new(MenuModels.Where, Is: IsBoxed ? [nameof(SystemPlace.Title), nameof(SystemPlace.ShortPause)] : [nameof(SystemPlace.Trek), nameof(SystemPlace.Battle)]);

        /// <summary>The track that it comes and goes by.</summary>
        public string Track { get; } = IsBoxed ? "slowly" : "quickly";

        /// <summary>How long that is: the ticks it takes, in whole ones.</summary>
        public int Ticks { get; } = (int)MathF.Ceiling(Fade);

        /// <summary>How much of it there is, which goes down by as much a tick as it came up by.</summary>
        public MenuValue<float> Shown => new(Track, null, [new(0, 0), new(Fade, 1)], new Dictionary<string, IReadOnlyList<MenuStop<float>>> { [Gone] = [new(Ticks - Fade, 0), new(Ticks, 1)] });
    }

    private const string Gone = "gone", There = "there";

    private static readonly Side Paper = new("paper", false, 4.25f, Red), Boxed = new("boxed", true, 12.75f, Pale);

    private static RecordId Menu(string name) => RecordId.Named(RecordTypes.Menu, name);
    private static RecordId Look(string name) => RecordId.Named(RecordTypes.MenuLook, name);

    private static MenuValue<MenuSize> Px(int pixels) => MenuSize.Pixels(pixels);
    private static MenuValue<MenuSize> All => MenuSize.Percent(100);
    private static MenuValue<RecordId> Of(RecordId image) => new(null, image);
    private static MenuGate Is(string value, params string[] of) => new(value, Is: of);
    private static MenuGate IsPage(params SystemPage[] pages) => new(MenuModels.Page, Is: [.. pages.Select(p => p.ToString())]);
    private static MenuGate Not(string value) => new(value, Inverted: true);

    // ---- Looks -------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// What the menus are written in. On paper that's <c>COLOR_RED1</c>, the cursor's row from <c>COLOR_BROWN2</c> to <c>COLOR_PURPLE1</c>, and in the options to a dark brown that's almost clear (<c>WidgetOptionsConfig::Tick</c>); in a
    /// box it's off-white, the cursor's row from the scroll menu's grey to white, and in the options down to that grey.
    /// </summary>
    public static IReadOnlyList<MenuLookRecord> Looks { get; } =
    [
        new(Box, "The box behind the title's menus and the short pause", Box: BoxStyle.Popup),
        .. new[] { Paper, Boxed }.SelectMany(LooksOf),
        new(Slot, "Where the next letter of a name goes", Box: new BoxStyle(DarkGrey)),
        new(SlotLit, "Where the next letter of a name goes, at its brightest", Box: new BoxStyle(LightGrey)),
    ];

    /// <summary>One of 1.0's pulses, which goes toward a colour by whole parts of a step, so it turns back a little short of it (<c>WidgetScrollMenu.Step</c>).</summary>
    /// <param name="steps">How many steps it would take to be there.</param>
    /// <param name="turn">The step it turns back at.</param>
    private static ColorPulse Reaching(Rgba from, Rgba to, int steps, int turn)
    {
        return new(new Rgba(Part(from.R, to.R), Part(from.G, to.G), Part(from.B, to.B), Part(from.A, to.A)), 2 * turn);

        byte Part(byte a, byte b) => (byte)(a + (b - a) / steps * turn);
    }

    private static IEnumerable<MenuLookRecord> LooksOf(Side side)
    {
        var (on, from, to) = side.IsBoxed ? (" in a box", Grey, White) : ("", new Rgba(68, 42, 34, 255), new Rgba(151, 141, 191, 255));
        var chosen = new MenuChosen(Pulse: Reaching(side.Ink, side.IsBoxed ? Grey : Brown with { A = 15 }, 20, 20));
        var heading = side.IsBoxed ? Dim : new Rgba(90, 55, 45, 255);
        return
        [
            new(side.Of("system_item"), $"The System tab's list{on}", Color: side.Ink, Chosen: new MenuChosen(from, Reaching(from, to, 20, 19))),
            new(side.Of("system_note"), $"What the System tab says besides{on}", Color: side.IsBoxed ? Dim : Brown),
            new(side.Of("options_row"), $"The options{on}", Color: side.Ink, Chosen: chosen),
            new(side.Of("options_row_slim"), $"What an option is set to{on}, where it's long", Font: Slim, Color: side.Ink, Chosen: chosen),
            new(side.Of("options_heading"), $"The options' headings{on}, and a control that waits for a button", Color: heading),
            new(side.Of("options_heading_slim"), $"A control that waits for a button{on}, where that's long", Font: Slim, Color: heading),
            new(side.Of("saves_text"), $"What the save and load screens say of a game{on}", Color: side.Ink),
            new(side.Of("saves_text_slim"), $"A saved game's name{on}, where it's long", Font: Slim, Color: side.Ink),
            new(side.Of("saves_action"), $"What can be done with a saved game{on}", Color: side.Ink, Chosen: new MenuChosen(from, Reaching(from, to, 15, 14))),
            new(side.Of("naming_letter"), $"A name's letters{on} as it's entered", Color: side.Ink, Chosen: new MenuChosen(DarkGrey, new ColorPulse(LightGrey, 54))),
            new(side.Of("naming_key"), $"The keys{on} that a name is entered with", Color: side.Ink, Chosen: new MenuChosen(new Rgba(0, 0, 0, 255))),
        ];
    }

    // ---- The list ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The list, on the tab's paper: "Menu" with its rows 16 apart under it, in the middle of the frame together, and the arrow to the Party tab. Its paper is there under its pages too. In a box its title is at y 75 and its
    /// rows 19 apart from y 115, the box as tall as they are (<c>IntroMenu.ShowList</c>); the title's version is where the next row would be, with Update closer under it.
    /// </summary>
    /// <remarks>1.0 has the rows centred on x 160 with half a pixel to the left, which a list of an odd width has.</remarks>
    public static MenuRecord SystemMenu => Made(System, MenuKind.System, "The System tab", 12.75f, new()
    {
        ["menu"] = new(Width: All, Height: All),
        ["paper"] = new("menu", At: Middle, Width: Px(320), Height: Px(240), Image: Of(MenuImages.SystemTab), Visible: Paper.Here),
        ["paper_page"] = new("paper", Width: All, Height: All, Change: new MenuChange([MenuModels.Page], Paper.Fade)),
        ["paper_list"] = new("paper_page", At: new Vector2(0, 0.5f), X: 90, Y: 1, Width: Px(141), Stack: MenuStack.Column, Align: Top, Gap: 14, Visible: IsPage(SystemPage.List)),
        ["paper_title"] = new("paper_list", Image: Of(MenuImages.MenuTitle)),
        ["paper_items"] = new("paper_list", 1, Width: MenuSize.Fill, Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Items, Item)),
        ["paper_item"] = ItemOf(Paper, "paper_items", 16),
        ["to_party"] = new("paper_page", 1, X: 168, Y: 201, Padding: new MenuSides(2, 3, 2, 3), Image: Of(MenuImages.SliderRight), Tint: Red, Press: MenuModels.TabNext, Visible: IsPage(SystemPage.List)),
        // What shows of the tabs beside it, on a wider screen.
        ["tab_left"] = new("paper", 1, X: -1000, Y: 30, Width: Px(1000), Height: Px(180), Press: MenuModels.TabPrevious, Visible: IsPage(SystemPage.List)),
        ["tab_right"] = new("paper", 2, X: 320, Y: 30, Width: Px(1000), Height: Px(180), Press: MenuModels.TabNext, Visible: IsPage(SystemPage.List)),
        // Its paper again, over it as the tabs go by.
        ["veil"] = new("paper", 3, Image: Of(MenuImages.SystemTab), Opacity: new MenuValue<float>(MenuModels.TabPosition, null, [new(0, 0), new(1, 0.6f)])),
        ["boxed"] = new("menu", 1, At: Middle, Width: Px(320), Height: Px(240), Visible: Boxed.Here),
        ["boxed_page"] = new("boxed", Width: All, Height: All, Change: new MenuChange([MenuModels.Page], Boxed.Fade)),
        ["boxed_list"] = new("boxed_page", X: 94, Y: 67, Width: Px(132), Stack: MenuStack.Column, Align: Top, Padding: new MenuSides(Top: 8, Bottom: 13), Look: Box, Visible: IsPage(SystemPage.List)),
        ["boxed_title"] = new("boxed_list", Margin: new MenuSides(Bottom: 14), Image: Of(MenuImages.MenuTitle)),
        ["boxed_items"] = new("boxed_list", 1, Width: MenuSize.Fill, Margin: new MenuSides(Left: -4, Right: -5), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Items, Item)),
        ["boxed_item"] = ItemOf(Boxed, "boxed_items", 19) with { Visible = Is(ItemIs, [.. Enum.GetNames<SystemItem>().Where(n => n != nameof(SystemItem.Update))]) },
        ["version"] = new("boxed_list", 2, Width: MenuSize.Fill, Height: Px(13), Margin: new MenuSides(Left: -4, Right: -5), Padding: new MenuSides(Top: 2), Look: Boxed.Of("system_note"),
            Text: $"{{{MenuModels.Version}}}", TextAlign: MenuTextAlign.Center, Visible: new MenuGate(MenuModels.Version)),
        ["update"] = new("boxed_list", 3, Width: MenuSize.Fill, Margin: new MenuSides(Left: -4, Right: -5), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Items, Item)),
        ["update_item"] = ItemOf(Boxed, "update", 13) with { Visible = Is(ItemIs, nameof(SystemItem.Update)) },
        ["foot"] = new("boxed_list", 4, Height: Px(6), Visible: new MenuGate(MenuModels.Version)),
    });

    private const string ItemIs = $"{Item}.{MenuModels.ItemIs}";

    private static MenuElement ItemOf(Side side, string list, int height) =>
        new(list, At: Top, Height: Px(height), Padding: new MenuSides(Top: 2), Look: side.Of("system_item"), Text: $"{{{Item}.{MenuModels.ItemText}}}");

    // ---- The options -------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The options, as the user laid them out for the port's pages under the original's title: its volumes with their rope bars from x 84, 32 apart from y 74, and the rest 16 apart, a page's links centred and its settings at
    /// x 72 with what they're set to at x 204, eight in sight; and the controls 12 apart, nine lines in sight, a heading one of them, under the device whose they are. In a box each page is where it is on paper, but
    /// moved so that the box is in the middle.
    /// </summary>
    public static MenuRecord OptionsMenu => Made(Options, MenuKind.Options, "The options", null, new(
        ((IEnumerable<KeyValuePair<string, MenuElement>>)new Dictionary<string, MenuElement> { ["menu"] = new(Width: All, Height: All) }).Concat(OptionsOn(Paper)).Concat(OptionsOn(Boxed))));

    private const string RowIs = $"{Row}.{MenuModels.OptionIs}", RowSort = $"{Row}.{MenuModels.OptionSort}", RowText = $"{{{Row}.{MenuModels.OptionText}}}", RowValue = $"{{{Row}.{MenuModels.OptionValue}}}",
        RowGap = $"{Row}.{MenuModels.OptionGap}", RowWaits = $"{Row}.{MenuModels.OptionWaits}";

    private const string Above = $"{MenuModels.Options}.{MenuModels.Above}", Below = $"{MenuModels.Options}.{MenuModels.Below}";

    private static Dictionary<string, MenuElement> OptionsOn(Side side)
    {
        var (its, text, heading) = (new Dictionary<string, MenuElement>(), side.Of("options_row"), side.Of("options_heading"));
        string N(string name) => $"{side.Name}_{name}";

        its[side.Name] = new("menu", side.IsBoxed ? 1 : 0, At: Middle, Width: Px(320), Height: Px(240), Visible: side.Here, Opacity: side.Shown);
        its[N("page")] = new(side.Name, Width: All, Height: All, Change: new MenuChange([MenuModels.Page], side.Fade));

        // A page's place, whose corner is 12 left of its rows and 6 above its title, and the room under its rows.
        string Page(OptionsPage page, int left, int? width, int? height, MenuValue<int>? y = null)
        {
            var name = N(page.ToString().ToLowerInvariant());
            its[name] = new(N("page"), (int)page, At: side.IsBoxed ? Middle : null, X: side.IsBoxed ? 0 : left, Y: side.IsBoxed ? y ?? 0 : 34, Width: width is { } w ? Px(w) : null, Height: height is { } h ? Px(h) : null,
                Padding: new MenuSides(Bottom: height is null ? 8 : 0), Look: side.IsBoxed ? Box : null, Visible: Is(MenuModels.Page, page.ToString()));
            // On paper it's in the middle of the frame, wherever its page is.
            its[$"{name}_title"] = new(name, At: side.IsBoxed ? Top : null, X: side.IsBoxed ? 0 : 117 - left, Y: 6, Image: Of(MenuImages.OptionsTitle));
            return name;
        }

        // The arrow of the pause menu's lists, for more above or below, with its middle at a height of the frame's.
        void Arrow(string page, bool isUp, int middle) =>
            its[$"{page}_{(isUp ? "above" : "below")}"] = new(page, isUp ? 8 : 9, X: 222, Y: middle - 38, Image: Of(MenuImages.SliderRight), Turn: isUp ? -90 : 90, Tint: side.Ink, Visible: new MenuGate(isUp ? Above : Below));

        // ---- The links, on their own lines. One that's set to something says so after it.
        var main = Page(OptionsPage.Main, 72, 176, null);
        its[$"{main}_rows"] = new(main, 1, Width: Px(233), Margin: new MenuSides(Left: -28, Top: 40, Right: -29, Bottom: -5), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Options, Row));
        its[$"{main}_row"] = new($"{main}_rows", Width: MenuSize.Fill, Stack: MenuStack.Column);
        its[$"{main}_link"] = new($"{main}_row", Width: MenuSize.Fill, Height: Px(16), Look: text, Text: RowText, TextAlign: MenuTextAlign.Center, Visible: Is(RowSort, nameof(OptionKind.Link), nameof(OptionKind.Command)));
        its[$"{main}_choice"] = new($"{main}_row", 1, Width: MenuSize.Fill, Height: Px(16), Look: text, Text: $"{RowText}: {RowValue}", TextAlign: MenuTextAlign.Center, Visible: Is(RowSort, nameof(OptionKind.Choice)));
        its[$"{main}_gap"] = new($"{main}_row", 2, Height: Px(8), Visible: new MenuGate(RowGap));

        // ---- The volumes: the rope whole and faint, and again as far as the volume goes.
        var audio = Page(OptionsPage.Audio, 72, 176, null);
        its[$"{audio}_rows"] = new(audio, 1, Width: Px(232), Margin: new MenuSides(Left: -28, Top: 40, Right: -28, Bottom: -3), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Options, Row));
        its[$"{audio}_row"] = new($"{audio}_rows", Width: MenuSize.Fill, Height: Px(32), Press: MenuModels.Choose);
        its[$"{audio}_label"] = new($"{audio}_row", X: 40, Look: text, Text: RowText);
        its[$"{audio}_bar"] = new($"{audio}_row", 1, X: 40, Y: 11, Width: Px(152), Height: Px(18), Image: Of(MenuImages.VolumeBar), Tint: Grey with { A = 63 }, Press: MenuModels.SetVolume);
        its[$"{audio}_loud"] = new($"{audio}_bar", Width: new MenuValue<MenuSize>($"{Row}.{MenuModels.OptionShare}", null, [new(0, MenuSize.Percent(0)), new(1, MenuSize.Percent(100))]), Height: MenuSize.Fill, Clip: new MenuClipping());
        its[$"{audio}_rope"] = new($"{audio}_loud", Image: Of(MenuImages.VolumeBar), Tint: side.Ink);

        // ---- Settings with what they're set to beside them.
        foreach (var page in new[] { OptionsPage.Video, OptionsPage.Enhancements, OptionsPage.Mods })
        {
            // The box is as wide as the widest that anything on it can be set to, so that changing one doesn't move it, or as the arrows need.
            var (isLong, isMods) = (page != OptionsPage.Video, page == OptionsPage.Mods);
            // 1.0's divisions go toward 0, so a box that's taller than the frame allows is a pixel lower.
            var name = Page(page, 60, isLong ? 256 : null, null, isLong ? new MenuValue<int>(Above, null, [new(0, 1), new(1, 0)]) : null);
            its[$"{name}_rows"] = new(name, 1, Width: Px(isLong ? 260 : 232), MaxHeight: isLong ? new MenuValue<int>(Above, null, [new(0, 136), new(1, 128)]) : null, Margin: new MenuSides(Left: -16, Top: 40, Right: isLong ? 12 : -60, Bottom: -5),
                Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Options, Row), Scroll: isLong ? new MenuScroll(Keep: MenuKeep.Middle, Step: 16) : null);
            its[$"{name}_row"] = new($"{name}_rows", Width: MenuSize.Fill, Stack: MenuStack.Column);
            its[$"{name}_line"] = new($"{name}_row", Width: MenuSize.Fill, Height: Px(16));
            // What a mod calls its settings is its own to say.
            its[$"{name}_label"] = isMods ? new($"{name}_line", X: 28, MaxWidth: 126, Look: text, Text: RowText, Ellipsis: true) : new($"{name}_line", X: 28, Look: text, Text: RowText);
            if (isMods)
            {
                its[$"{name}_heading"] = new($"{name}_row", -1, Width: Px(233), Height: Px(16), Margin: new MenuSides(Left: side.IsBoxed ? 28 : 8), Look: heading, Text: $"{{{Row}.{MenuModels.OptionHeading}}}", TextAlign: MenuTextAlign.Center,
                    Visible: new MenuGate($"{Row}.{MenuModels.OptionHeading}"));
            }
            // What a menu style is called is its mod's to say.
            its[$"{name}_value"] = new($"{name}_line", 1, X: 160, MaxWidth: 100, Look: text, Text: RowValue, Ellipsis: true, Press: MenuModels.StepValue);
            if (!isLong)
            {
                its[$"{name}_sizes"] = new(name, 2, Height: Px(0), Margin: new MenuSides(Left: 144, Right: 12), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Options, Row), Opacity: 0);
                its[$"{name}_size"] = new($"{name}_sizes", MaxWidth: 100, Look: text, Text: $"{{{Row}.{MenuModels.OptionValues}}}");
                continue;
            }
            if (!isMods)
            {
                // What sets the first of them off from the rest goes as soon as that's out of sight.
                its[$"{name}_first"] = new($"{name}_row", 1, Visible: Not(Above));
                its[$"{name}_gap"] = new($"{name}_first", Height: Px(8), Visible: new MenuGate(RowGap));
            }
            Arrow(name, true, 90);
            Arrow(name, false, 182);
        }

        // ---- The controls. A heading, and what sets the last few off, take a line, at the foot of the row before it.
        var controls = Page(OptionsPage.Controls, 60, 256, 187, 1);
        its[$"{controls}_device"] = new(controls, 1, X: -16, Y: 36, Width: Px(260), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Options, Row));
        Line($"{controls}_device", "device_row", 16, Is(RowIs, nameof(OptionSetting.Device)));
        its[$"{controls}_rows"] = new(controls, 2, X: -16, Y: 54, Width: Px(260), Height: Px(108), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Options, Row), Scroll: new MenuScroll(Keep: MenuKeep.Middle, Step: 12));
        its[$"{controls}_row"] = new($"{controls}_rows", Width: MenuSize.Fill, Stack: MenuStack.Column);
        Line($"{controls}_row", "row_line", 12, Is(RowIs, [.. Enum.GetNames<OptionSetting>().Where(n => n != nameof(OptionSetting.Device))]));
        // On paper a little right of the frame's middle, as the rows are, and in the middle of the box.
        var middle = side.IsBoxed ? 28 : 8;
        its[$"{controls}_heading"] = new($"{controls}_row", 1, Width: Px(233), Height: Px(12), Margin: new MenuSides(Left: middle), Look: heading, Text: $"{{{Row}.{MenuModels.OptionHeadingNext}}}", TextAlign: MenuTextAlign.Center,
            Visible: new MenuGate($"{Row}.{MenuModels.OptionHeadingNext}"));
        its[$"{controls}_gap"] = new($"{controls}_row", 2, Height: Px(12), Visible: new MenuGate(RowGap));
        Arrow(controls, true, 104);
        Arrow(controls, false, 176);
        its[$"{controls}_message"] = Foot(3, MenuModels.OptionMessage);
        its[$"{controls}_quiet"] = new(controls, 4, Width: All, Height: All, Visible: Not(MenuModels.OptionMessage));
        its[$"{controls}_hint"] = Foot(5, MenuModels.OptionHint) with { Parent = $"{controls}_quiet" };
        return its;

        MenuElement Foot(int order, string value) => new(controls, order, X: middle - 16, Y: 168, Width: Px(233), Look: side.Of("saves_text"), Text: $"{{{value}}}", TextAlign: MenuTextAlign.Center);

        // A control and its buttons. The one that waits for a button stops pulsing, and is as dark as the headings.
        void Line(string parent, string line, int height, MenuGate there)
        {
            line = $"{controls}_{line}";
            its[line] = new(parent, Width: MenuSize.Fill, Height: Px(height), Visible: there);
            foreach (var (part, look, gate) in new[] { ("set", "options_row", Not(RowWaits)), ("waits", "options_heading", new MenuGate(RowWaits)) })
            {
                its[$"{line}_{part}"] = new(line, Width: All, Height: All, Visible: gate);
                its[$"{line}_{part}_label"] = new($"{line}_{part}", X: 28, Look: side.Of(look), Text: RowText);
                its[$"{line}_{part}_value"] = new($"{line}_{part}", 1, X: 144, MaxWidth: 116, Look: side.Of(look), Narrow: side.Of(look + "_slim"), Text: RowValue, Press: MenuModels.StepValue);
            }
        }
    }

    // ---- The saves ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The save and load screens: a saved game at a time, its picture drawn 104 × 78, its party's portraits 40 square, an arrow for which ways there are more, its name and how long it was played, and what can be done with it
    /// in the corner. They slide by, 219 apart, in 30 ticks (<c>WidgetGroup.Next</c>), cut to their panel (<c>SaveMenu.Actions</c>, <c>0x8007e658</c>), but for the name and the hours, whose long ones hang over it.
    /// </summary>
    public static MenuRecord SavesMenu => Made(Saves, MenuKind.Saves, "The save and load screens", null, new(
        ((IEnumerable<KeyValuePair<string, MenuElement>>)new Dictionary<string, MenuElement> { ["menu"] = new(Width: All, Height: All) }).Concat(SavesOn(Paper)).Concat(SavesOn(Boxed))));

    private static Dictionary<string, MenuElement> SavesOn(Side side)
    {
        var (its, text) = (new Dictionary<string, MenuElement>(), side.Of("saves_text"));
        string N(string name) => $"{side.Name}_{name}";
        const string its_ = MenuModels.ShownSave + ".";

        its[side.Name] = new("menu", side.IsBoxed ? 1 : 0, At: Middle, Width: Px(320), Height: Px(240), Visible: side.Here, Opacity: side.Shown);
        if (side.IsBoxed)
            its[N("box")] = new(side.Name, X: 67, Y: 24, Width: Px(219), Height: Px(192), Look: Box);
        its[N("panel")] = new(side.Name, 2, X: 67, Y: 24, Width: Px(219), Height: Px(192), Clip: new MenuClipping());
        foreach (var (name, image, gate) in new[] { ("save", MenuImages.SaveTitle, new MenuGate(MenuModels.Saving)), ("load", MenuImages.LoadTitle, Not(MenuModels.Saving)) })
            its[N(name)] = side.IsBoxed ? new(N("panel"), At: Top, Image: Of(image), Visible: gate) : new(N("panel"), X: 65, Image: Of(image), Visible: gate);

        // What slides, from the panel's corner.
        its[N("slot")] = new(N("panel"), 1, Width: Px(219), Height: Px(192), Change: new MenuChange([MenuModels.SavesTurned], 30, MenuChangeHow.Slide, X: 219), Ease: MenuEase.Out);
        its[N("picture")] = new(N("slot"), X: 6, Y: 28, Width: Px(104), Height: Px(78), Image: new MenuValue<RecordId>(its_ + MenuModels.SavePicture, null));
        for (var i = 0; i < MenuModels.SavePortraits; i++)
            its[N($"portrait_{i + 1}")] = new(N("slot"), 1 + i, X: 6 + 55 * i, Y: 109, Width: Px(40), Height: Px(40), Image: new MenuValue<RecordId>(its_ + MenuModels.PortraitOf(i + 1), null));
        // One arrow for the ways there are more, each half of it to press for its own.
        its[N("more")] = new(N("slot"), 5, X: 116, Y: 75, Width: Px(47), Height: Px(12));
        its[N("before")] = new(N("more"), Width: All, Height: All, Visible: new MenuGate(MenuModels.SaveBefore));
        its[N("both")] = new(N("before"), Y: 2, Image: Of(MenuImages.SliderBoth), Tint: side.Ink, Visible: new MenuGate(MenuModels.SaveAfter));
        its[N("only_before")] = new(N("before"), Y: 2, Image: Of(MenuImages.SliderLeft), Tint: side.Ink, Visible: Not(MenuModels.SaveAfter));
        its[N("to_before")] = new(N("before"), 1, Width: Px(24), Height: Px(12), Press: MenuModels.SavePrevious);
        its[N("last")] = new(N("more"), 1, Width: All, Height: All, Visible: Not(MenuModels.SaveBefore));
        its[N("only_after")] = new(N("last"), Y: 2, Image: Of(MenuImages.SliderRight), Tint: side.Ink, Visible: new MenuGate(MenuModels.SaveAfter));
        its[N("to_after")] = new(N("more"), 2, X: 24, Width: Px(23), Height: Px(12), Press: MenuModels.SaveNext, Visible: new MenuGate(MenuModels.SaveAfter));

        // Under the pictures, which a long name goes by behind.
        its[N("words")] = new(side.Name, 1, X: 67, Y: 24, Width: Px(253), Height: Px(192), Clip: new MenuClipping());
        its[N("said")] = new(N("words"), Width: Px(253), Height: Px(192), Change: new MenuChange([MenuModels.SavesTurned], 30, MenuChangeHow.Slide, X: 219), Ease: MenuEase.Out);
        its[N("game")] = new(N("said"), Width: All, Height: All, Visible: new MenuGate(its_ + MenuModels.SaveThere));
        its[N("name")] = new(N("game"), X: 116, Y: 87, MaxWidth: 129, Look: text, Narrow: side.Of("saves_text_slim"), Text: $"{{{its_}{MenuModels.SaveName}}}");
        its[N("hours")] = new(N("game"), 1, X: 116, Y: 98, Look: text, Text: $"{{{its_}{MenuModels.SaveHours}}}");
        // A new one that's still to be made, or that there are none, which is on one line under the title.
        its[N("no_game")] = new(N("said"), 1, Width: All, Height: All, Visible: Not(its_ + MenuModels.SaveThere));
        its[N("new_game")] = new(N("no_game"), X: 116, Y: 87, Width: Px(125), Look: side.Of("system_note"), Text: $"{{{its_}{MenuModels.SaveName}}}", Wrap: true, Visible: new MenuGate(MenuModels.Saving));
        its[N("no_games")] = new(N("no_game"), 1, X: side.IsBoxed ? -7 : 6, Y: 87, Width: Px(233), Look: side.Of("system_note"), Text: $"{{{its_}{MenuModels.SaveName}}}", TextAlign: MenuTextAlign.Center, Visible: Not(MenuModels.Saving));

        // The cursor's row doesn't pulse under a question.
        its[N("actions")] = new(side.Name, 3, X: 237, Y: 180, Width: Px(83), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Actions, Action));
        its[N("action")] = new(N("actions"), Width: MenuSize.Fill, Height: Px(11), Look: side.Of("saves_action"), Text: $"{{{Action}.{MenuModels.ActionText}}}", Visible: Not(MenuModels.Asking));
        its[N("action_asked")] = new(N("actions"), 1, Width: MenuSize.Fill, Height: Px(11), Look: text, Text: $"{{{Action}.{MenuModels.ActionText}}}", Visible: new MenuGate(MenuModels.Asking));
        return its;
    }

    // ---- The name entry ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// The name entry: the name centred at y 85 with the letter that's being chosen going between two greys, or a line where the next goes, and the keys 15 square from (60, 110), thirteen in a row, the cursor over one and
    /// its letter black.
    /// </summary>
    public static MenuRecord NamingMenu => Made(Naming, MenuKind.Naming, "The name entry", null, new(
        ((IEnumerable<KeyValuePair<string, MenuElement>>)new Dictionary<string, MenuElement> { ["menu"] = new(Width: All, Height: All) }).Concat(NamingOn(Paper)).Concat(NamingOn(Boxed))));

    /// <summary>How many keys the game's own menu has in a row, which the game record says, and how many rows that comes to.</summary>
    public const int NameColumns = 13, NameRows = 5;

    private static Dictionary<string, MenuElement> NamingOn(Side side)
    {
        var its = new Dictionary<string, MenuElement>();
        string N(string name) => $"{side.Name}_{name}";
        its[side.Name] = new("menu", side.IsBoxed ? 1 : 0, At: Middle, Width: Px(320), Height: Px(240), Visible: side.Here, Opacity: side.Shown);
        // From 8 left of the keys, and from y 43 to 179 (IntroMenu.ShowNameEntry, 0x800437f8).
        its[N("panel")] = new(side.Name, X: 52, Y: 43, Width: Px(216), Height: Px(136), Look: side.IsBoxed ? Box : null);
        its[N("title")] = new(N("panel"), At: Top, X: 1, Y: 7, Image: Of(MenuImages.EnterNameTitle));
        its[N("name")] = new(N("panel"), 1, X: -8, Y: 42, Width: Px(233), Height: Px(11));
        its[N("letters")] = new(N("name"), At: Top, Height: Px(11), Stack: MenuStack.Row, Rows: new MenuRows(MenuModels.NameLetters, Letter));
        its[N("letter")] = new(N("letters"), Look: side.Of("naming_letter"), Text: $"{{{Letter}.{MenuModels.LetterText}}}", Visible: Not($"{Letter}.{MenuModels.LetterSpace}"));
        its[N("space")] = new(N("letters"), 1, Width: Px(3), Visible: new MenuGate($"{Letter}.{MenuModels.LetterSpace}"));
        // It takes no room, so the name is centred without it.
        its[N("next")] = new(N("letters"), 2, Width: Px(0), Height: Px(11), Visible: Not($"{Letter}.{MenuModels.LetterThere}"));
        its[N("next_line")] = new(N("next"), X: 1, Y: 9, Width: Px(6), Height: Px(1), Look: Slot);
        its[N("next_lit")] = new(N("next"), 1, X: 1, Y: 9, Width: Px(6), Height: Px(1), Look: SlotLit, Opacity: new MenuValue<float>(MenuModels.NamePulse, null));
        for (var i = 0; i < NameRows; i++)
        {
            var line = N($"keys_{i + 1}");
            its[line] = new(N("panel"), 2 + i, X: 8, Y: 67 + 15 * i, Width: Px(15 * NameColumns), Height: Px(15), Stack: MenuStack.Row, Rows: new MenuRows(MenuModels.NameKeys, Key));
            its[$"{line}_key"] = new(line, Width: Px(15), Height: Px(15), Visible: Is($"{Key}.{MenuModels.KeyRow}", $"{i}"));
            its[$"{line}_cursor"] = new($"{line}_key", Image: Of(MenuImages.KeyCursor), Tint: new MenuValue<Rgba>(MenuModels.NamePulse, null, [new(0, DarkGrey), new(1, LightGrey)]), Visible: new MenuGate($"{Key}.{MenuModels.Chosen}"));
            its[$"{line}_text"] = new($"{line}_key", 1, At: Top, Y: 3, Look: side.Of("naming_key"), Text: $"{{{Key}.{MenuModels.KeyText}}}");
        }
        return its;
    }

    // ---- The title and the short pause -------------------------------------------------------------------------------------

    /// <summary>The title screen over what's behind it: the logo over its shadow, PRESS START as it goes on and off (<c>IntroMenu.ShowPressStart</c>), and the menu that comes up in their place.</summary>
    public static MenuRecord TitleMenu => new(Title, MenuKind.Title, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["title"] = new(Width: All, Height: All),
        ["cards"] = new("title", Width: All, Height: All, Screen: new MenuScreen("cards")),
        ["frame"] = new("title", 1, At: Middle, Width: Px(320), Height: Px(240), Opacity: new MenuValue<float>(MenuModels.TitleLogo, null)),
        ["shadow"] = new("frame", X: 40, Y: 20, Image: Of(MenuImages.LogoShadow)),
        ["logo"] = new("frame", 1, X: 54, Y: 20, Image: Of(MenuImages.Logo)),
        ["start"] = new("frame", 2, X: 123, Y: 205, Visible: Not(MenuModels.TitleMenu)),
        ["press_start"] = new("start", Image: Of(MenuImages.PressStart), Visible: new MenuGate(MenuModels.TitlePressStart)),
        ["menu"] = new("title", 2, Width: All, Height: All, Screen: new MenuScreen("system"), Visible: new MenuGate(MenuModels.TitleMenu)),
    }, "The title screen", Styles: InAll("title"));

    /// <summary>The short pause, the port's: the world as dark as it is behind the pause menu, and its menu over it, which goes as the world brightens.</summary>
    public static MenuRecord ShortPauseMenu => new(ShortPause, MenuKind.ShortPause, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["pause"] = new(Width: All, Height: All),
        ["darkness"] = new("pause", Width: All, Height: All, Look: PauseMenus.Shade, Opacity: new MenuValue<float>(MenuModels.Dark, null, [new(0, 0), new(1, 1 - 128 / 255f)])),
        ["menu"] = new("pause", 1, Width: All, Height: All, Opacity: new MenuValue<float>(MenuModels.PauseHere, null), Screen: new MenuScreen("system")),
    }, "The short pause", Styles: InAll("pause"));

    public static IReadOnlyList<MenuRecord> Records => [SystemMenu, OptionsMenu, SavesMenu, NamingMenu, TitleMenu, ShortPauseMenu];

    private static Dictionary<RecordId, MenuInStyle> InAll(string root) => Engine.Menus.Styles.ToDictionary(s => s.Id, s => new MenuInStyle(s.Lines, root));

    /// <param name="fadeIn">How long it takes to come up, or null for as long as each of its sides does.</param>
    private static MenuRecord Made(RecordId id, MenuKind kind, string label, float? fadeIn, Dictionary<string, MenuElement> elements)
    {
        if (fadeIn is { } ticks)
            return new(id, kind, MenuResolution.Lines, elements, label, FadeIn: ticks, Styles: InAll("menu"));
        Side[] sides = [Paper, Boxed];
        return new(id, kind, MenuResolution.Lines, elements, label, Styles: InAll("menu"), Tracks: sides.ToDictionary(s => s.Track, s => new MenuTrack(new Dictionary<string, int> { [Gone] = 0, [There] = s.Ticks })),
            Transitions: new Dictionary<string, MenuTransition> { ["opening"] = new([.. sides.Select(s => new MenuMove(s.Track, There))]), ["closing"] = new([.. sides.Select(s => new MenuMove(s.Track, Gone))]) });
    }
}
