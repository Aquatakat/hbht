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
/// Each is one set of elements, on the pause menu's paper and in the feathered black box that the title and the short pause have. What's otherwise there goes by <c>where</c>: the looks, the arrows' colour, how long it
/// takes to come and go, and how tall the options are.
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

    /// <summary>How many ticks a page takes to come and to go, which the core counts too (<c>SystemMenu.Fading</c>).</summary>
    private static readonly MenuValue<int> Fade = Where(5, 13);

    /// <summary>What a page is written in, for its arrows.</summary>
    private static readonly MenuValue<Rgba> Ink = Where(Red, Pale);

    private static RecordId Menu(string name) => RecordId.Named(RecordTypes.Menu, name);
    private static RecordId Look(string name) => RecordId.Named(RecordTypes.MenuLook, name);

    private static MenuValue<MenuSize> Px(int pixels) => MenuSize.Pixels(pixels);
    private static MenuValue<MenuSize> All => MenuSize.Percent(100);
    private static MenuValue<RecordId> Of(RecordId image) => new(null, image);
    private static MenuGate Is(string value, params string[] of) => new(value, Is: of);
    private static MenuGate Not(string value) => new(value, Inverted: true);

    /// <summary>What's one thing on the pause menu's paper, a battle's too, and another in a box.</summary>
    private static MenuValue<T> Where<T>(T onPaper, T inBox) where T : struct =>
        new(MenuModels.Where, null, [new(nameof(SystemPlace.Trek), onPaper), new(nameof(SystemPlace.Title), inBox), new(nameof(SystemPlace.ShortPause), inBox)]);

    /// <summary>A look, and the title's of it in a box.</summary>
    private static MenuValue<RecordId> Worn(string look) => Where(Look(look), Look("title_" + look));

    // ---- Looks -------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// What the menus are written in. On paper that's <c>COLOR_RED1</c>, the cursor's row from <c>COLOR_BROWN2</c> to <c>COLOR_PURPLE1</c>, and in the options to a dark brown that's almost clear (<c>WidgetOptionsConfig::Tick</c>); in a
    /// box it's off-white, the cursor's row from the scroll menu's grey to white, and in the options down to that grey.
    /// </summary>
    public static IReadOnlyList<MenuLookRecord> Looks { get; } = [.. LooksOf(isBoxed: false), .. LooksOf(isBoxed: true)];

    private static IEnumerable<MenuLookRecord> LooksOf(bool isBoxed)
    {
        var (on, ink, from, to) = isBoxed ? (" in a box", Pale, Grey, White) : ("", Red, new Rgba(68, 42, 34, 255), new Rgba(151, 141, 191, 255));
        var chosen = new MenuChosen(Pulse: Menus.Reaching(ink, isBoxed ? Grey : Brown with { A = 15 }, 20, 20));
        var heading = isBoxed ? Dim : new Rgba(90, 55, 45, 255);
        RecordId Of(string look) => Look(isBoxed ? "title_" + look : look);
        return
        [
            new(Of("system_box"), isBoxed ? "The box behind the title's menus and the short pause" : "What's behind the System tab's menus, which is nothing, as they're on its paper", Box: isBoxed ? BoxStyle.Popup : null),
            new(Of("system_item"), $"The System tab's list{on}", Color: ink, Chosen: new MenuChosen(from, Menus.Reaching(from, to, 20, 19))),
            new(Of("system_note"), $"What the System tab says besides{on}", Color: isBoxed ? Dim : Brown),
            new(Of("options_row"), $"The options{on}", Slim: MenuSlim.TooWide, Color: ink, Chosen: chosen),
            new(Of("options_heading"), $"The options' headings{on}, and a control that waits for a button", Slim: MenuSlim.TooWide, Color: heading),
            new(Of("saves_text"), $"What the save and load screens say of a game{on}", Slim: MenuSlim.TooWide, Color: ink),
            new(Of("saves_action"), $"What can be done with a saved game{on}", Color: ink, Chosen: new MenuChosen(from, Menus.Reaching(from, to, 15, 14))),
            new(Of("naming_letter"), $"A name's letters{on} as it's entered", Color: ink, Chosen: new MenuChosen(DarkGrey, new ColorPulse(LightGrey, 54))),
            new(Of("naming_key"), $"The keys{on} that a name is entered with", Color: ink, Chosen: new MenuChosen(new Rgba(0, 0, 0, 255))),
        ];
    }

    // ---- The list ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The list: "Menu" with its rows 16 apart under it, in the middle of the frame together, and the release under them on the title. On the tab's paper, which is there under the other pages too, it has the arrow to the
    /// Party tab.
    /// </summary>
    public static MenuRecord SystemMenu => new(System, MenuKind.System, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["menu"] = new(At: Middle, Width: Px(320), Height: Px(240)),
        ["paper"] = new("menu", Image: Of(MenuImages.SystemTab), Visible: OnPaper),
        ["page"] = new("menu", 1, Width: All, Height: All, Change: new MenuChange([MenuModels.Page], Fade)),
        ["list"] = new("page", At: Middle, Width: Px(132), Stack: MenuStack.Column, Align: Top, Gap: 14, Padding: new MenuSides(Top: 10, Bottom: 10), Look: Worn("system_box"), Visible: IsList),
        ["title"] = new("list", Image: Of(MenuImages.MenuTitle)),
        ["items"] = new("list", 1, Width: MenuSize.Fill, Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Items, Item)),
        ["item"] = new("items", At: Top, Height: Px(16), Padding: new MenuSides(Top: 2), Look: Worn("system_item"), Text: $"{{{Item}.{MenuModels.ItemText}}}"),
        ["version"] = new("list", 2, Look: Worn("system_note"), Text: $"{{{MenuModels.Version}}}", Visible: new MenuGate(MenuModels.Version)),
        ["tabs"] = new("page", 1, Width: All, Height: All, Visible: OnPaper),
        ["to_party"] = new("tabs", X: 168, Y: 201, Padding: new MenuSides(2, 3, 2, 3), Image: Of(MenuImages.SliderRight), Tint: Red, Press: MenuModels.TabNext, Visible: IsList),
        // What shows of the tabs beside it, on a wider screen.
        ["tab_left"] = new("tabs", X: -1000, Y: 30, Width: Px(1000), Height: Px(180), Press: MenuModels.TabPrevious, Visible: IsList),
        ["tab_right"] = new("tabs", X: 320, Y: 30, Width: Px(1000), Height: Px(180), Press: MenuModels.TabNext, Visible: IsList),
        // Its paper again, over it as the tabs go by.
        ["veil"] = new("menu", 2, Image: Of(MenuImages.SystemTab), Opacity: new MenuValue<float>(MenuModels.Veil, null), Visible: OnPaper),
    }, "The System tab", FadeIn: Fade, Styles: InAll("menu"));

    private static MenuGate OnPaper => Is(MenuModels.Where, nameof(SystemPlace.Trek), nameof(SystemPlace.Battle));

    private static MenuGate IsList => Is(MenuModels.Page, nameof(SystemPage.List));

    // ---- The options -------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The options, as the user laid them out for the port's pages under the original's title: the links on lines of their own, the volumes with their rope bars, 32 apart, the settings with what
    /// they're set to beside them, 16 apart and nine lines in sight, and the controls 12 apart, nine lines in sight, under the device whose they are. A heading, and what sets a row off, is a line of a list that scrolls. In a
    /// box a page is as tall as it has to be, in the middle of the screen. On paper they're all as tall as the tallest, so that the title stays where it is, and further right, clear of the roller, as 1.0's.
    /// </summary>
    public static MenuRecord OptionsMenu => new(Options, MenuKind.Options, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["menu"] = new(At: Middle, X: Where(28, 0), MinHeight: Where(187, 0), Look: Worn("system_box"), Change: new MenuChange([MenuModels.Page], Fade)),
        ["title"] = new("menu", At: Top, Y: 6, Image: Of(MenuImages.OptionsTitle)),

        // One that's set to something says so after it.
        ["links"] = new("menu", 1, Width: Px(176), Margin: new MenuSides(Top: 40, Bottom: 3), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Options, Row), Visible: IsPage(OptionsPage.Main)),
        ["link"] = new("links", Width: MenuSize.Fill, Height: Line(16, 24), Look: Worn("options_row"), Text: RowText, TextAlign: MenuTextAlign.Center, Visible: Is(RowSort, nameof(OptionKind.Link), nameof(OptionKind.Command))),
        ["link_set"] = new("links", 1, Width: MenuSize.Fill, Height: Line(16, 24), Look: Worn("options_row"), Text: $"{RowText}: {RowValue}", TextAlign: MenuTextAlign.Center, Visible: Is(RowSort, nameof(OptionKind.Choice))),

        // The rope whole and faint, and again as far as the volume goes. It takes a press beside its ends too, as nothing or as loud as it goes.
        ["volumes"] = new("menu", 1, Width: Px(176), Margin: new MenuSides(Top: 40, Bottom: 5), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Options, Row), Visible: IsPage(OptionsPage.Audio)),
        ["volume"] = new("volumes", Width: MenuSize.Fill, Height: Px(32), Press: MenuModels.Choose),
        ["volume_label"] = new("volume", X: 12, Look: Worn("options_row"), Text: RowText),
        ["volume_bar"] = new("volume", 1, Y: 11, Width: All, Height: Px(18), Padding: new MenuSides(Left: 12, Right: 12), Image: Of(MenuImages.VolumeBar), Tint: Grey with { A = 63 }, Press: MenuModels.SetVolume),
        ["volume_loud"] = new("volume_bar", Width: new MenuValue<MenuSize>($"{Row}.{MenuModels.OptionShare}", null, Each: new MenuAmount(100, true)), Height: MenuSize.Fill, Clip: new MenuClipping()),
        ["volume_rope"] = new("volume_loud", Image: Of(MenuImages.VolumeBar), Tint: Ink),

        // What a mod calls its settings, and what a menu style is called, are its mod's to say, so they're cut short where they have to be.
        ["settings"] = new("menu", 1, Width: Px(256), MaxHeight: 144, Margin: new MenuSides(Top: 40, Bottom: 3), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Options, Row),
            Scroll: new MenuScroll(Keep: MenuKeep.Middle, Step: 16), Visible: IsPage(OptionsPage.Video, OptionsPage.Enhancements, OptionsPage.Mods)),
        ["setting"] = new("settings", Width: MenuSize.Fill, Stack: MenuStack.Column),
        ["setting_heading"] = new("setting", Width: MenuSize.Fill, Height: Px(16), Look: Worn("options_heading"), Text: RowHeading, TextAlign: MenuTextAlign.Center, Visible: HasHeading),
        ["setting_line"] = new("setting", 1, Width: MenuSize.Fill, Height: Line(16, 32)),
        ["setting_label"] = new("setting_line", X: 12, MaxWidth: 126, Look: Worn("options_row"), Text: RowText, Ellipsis: true),
        ["setting_value"] = new("setting_line", 1, X: 144, MaxWidth: 98, Look: Worn("options_row"), Text: RowValue, Ellipsis: true, Press: MenuModels.StepValue),

        // The device is the first of the rows, and stays where it is as the rest scroll. There's room under them for what there is to say.
        ["device"] = new("menu", 1, Width: Px(256), Margin: new MenuSides(Top: 36), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Options, Row), Visible: IsPage(OptionsPage.Controls)),
        ["device_line"] = new("device", Width: MenuSize.Fill, Height: Px(16), Visible: Is(RowIs, nameof(OptionSetting.Device))),
        ["device_label"] = new("device_line", X: 12, Look: Worn("options_row"), Text: RowText),
        ["device_value"] = new("device_line", 1, X: 124, Look: Worn("options_row"), Text: RowValue, Press: MenuModels.StepValue),
        ["controls"] = new("menu", 1, Width: Px(256), Height: Px(108), Margin: new MenuSides(Top: 54, Bottom: 25), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Options, Row),
            Scroll: new MenuScroll(Keep: MenuKeep.Middle, Step: 12), Visible: IsPage(OptionsPage.Controls)),
        ["control"] = new("controls", Width: MenuSize.Fill, Stack: MenuStack.Column, Visible: Is(RowIs, [.. Enum.GetNames<OptionSetting>().Where(n => n != nameof(OptionSetting.Device))])),
        ["control_heading"] = new("control", Width: MenuSize.Fill, Height: Px(12), Look: Worn("options_heading"), Text: RowHeading, TextAlign: MenuTextAlign.Center, Visible: HasHeading),
        ["control_line"] = new("control", 1, Width: MenuSize.Fill, Height: Line(12, 24)),
        ["control_label"] = new("control_line", X: 12, Look: Worn("options_row"), Text: RowText),
        ["control_value"] = new("control_line", 1, X: 124, MaxWidth: 118, Look: Worn("options_row"), Text: RowValue, Ellipsis: true, Press: MenuModels.StepValue, Visible: Not(RowWaits)),
        // That it waits for a button doesn't pulse, and is as dark as the headings.
        ["control_waiting"] = new("control_line", 1, X: 124, MaxWidth: 118, Look: Worn("options_heading"), Text: RowValue, Visible: new MenuGate(RowWaits)),
        ["message"] = new("menu", 2, At: Top, Y: 168, Look: Worn("saves_text"), Text: $"{{{MenuModels.OptionMessage}}}", Visible: new MenuGate(MenuModels.OptionMessage)),
        ["hint"] = new("menu", 2, At: Top, Y: 168, Look: Worn("saves_text"), Text: $"{{{MenuModels.OptionHint}}}", Visible: Not(MenuModels.OptionMessage)),

        // The arrow of the pause menu's lists, for more above or below.
        ["above"] = new("menu", 3, X: 231, Y: 70, Image: Of(MenuImages.SliderRight), Turn: -90, Tint: Ink, Visible: new MenuGate($"{MenuModels.Options}.{MenuModels.Above}")),
        ["below"] = new("menu", 3, X: 231, Y: 138, Image: Of(MenuImages.SliderRight), Turn: 90, Tint: Ink, Visible: new MenuGate($"{MenuModels.Options}.{MenuModels.Below}")),
    }, "The options", FadeIn: Fade, FadeOut: Fade, Styles: InAll("menu"));

    private const string RowIs = $"{Row}.{MenuModels.OptionIs}", RowSort = $"{Row}.{MenuModels.OptionSort}", RowText = $"{{{Row}.{MenuModels.OptionText}}}", RowValue = $"{{{Row}.{MenuModels.OptionValue}}}",
        RowHeading = $"{{{Row}.{MenuModels.OptionHeading}}}", RowWaits = $"{Row}.{MenuModels.OptionWaits}";

    private static MenuGate HasHeading => new($"{Row}.{MenuModels.OptionHeading}");

    private static MenuGate IsPage(params OptionsPage[] pages) => Is(MenuModels.Page, [.. pages.Select(p => p.ToString())]);

    /// <summary>How tall a row's line is, and how tall with the room that sets off what's after it.</summary>
    private static MenuValue<MenuSize> Line(int height, int withGap) => new($"{Row}.{MenuModels.OptionGap}", null, [new(0, MenuSize.Pixels(height)), new(1, MenuSize.Pixels(withGap))]);

    // ---- The saves ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The save and load screens: a saved game at a time, its picture drawn 104 × 78, its party's portraits 40 square, an arrow each way that there are more, its name and how long it was played, and what can be done with it
    /// in the corner. They slide by, 219 apart, in 30 ticks (<c>WidgetGroup.Next</c>), cut to their panel as they do (<c>SaveMenu.Actions</c>, <c>0x8007e658</c>).
    /// </summary>
    public static MenuRecord SavesMenu => new(Saves, MenuKind.Saves, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        // Right of the middle, clear of the roller, as 1.0's.
        ["menu"] = new(At: Middle, X: 17, Width: Px(219), Height: Px(192), Look: Worn("system_box")),
        ["title"] = new("menu", 1, At: Top, Image: new MenuValue<RecordId>(MenuModels.Saving, null, [new(0, MenuImages.LoadTitle), new(1, MenuImages.SaveTitle)])),
        ["save"] = new("menu", Width: All, Height: All, Change: new MenuChange([MenuModels.SavesTurned], 30, MenuChangeHow.Slide, X: 219, Clip: true), Ease: MenuEase.Out),
        ["picture"] = new("save", X: 6, Y: 28, Width: Px(104), Height: Px(78), Image: new MenuValue<RecordId>(Shown + MenuModels.SavePicture, null)),
        ["before"] = new("save", X: 116, Y: 75, Padding: new MenuSides(Top: 2, Bottom: 2), Image: Of(MenuImages.SliderLeft), Tint: Ink, Press: MenuModels.SavePrevious, Visible: new MenuGate(MenuModels.SaveBefore)),
        ["after"] = new("save", X: 156, Y: 75, Padding: new MenuSides(Top: 2, Bottom: 2), Image: Of(MenuImages.SliderRight), Tint: Ink, Press: MenuModels.SaveNext, Visible: new MenuGate(MenuModels.SaveAfter)),
        // A new one that's still to be made has a name and no more.
        ["name"] = new("save", X: 116, Y: 87, MaxWidth: 103, Look: Worn("saves_text"), Text: $"{{{Shown}{MenuModels.SaveName}}}", Ellipsis: true, Visible: new MenuGate(MenuModels.SaveCount)),
        ["hours"] = new("save", X: 116, Y: 98, Look: Worn("saves_text"), Text: $"{{{Shown}{MenuModels.SaveHours}}}"),
        ["portrait_1"] = Portrait(1),
        ["portrait_2"] = Portrait(2),
        ["portrait_3"] = Portrait(3),
        ["portrait_4"] = Portrait(4),
        ["none"] = new("menu", 1, At: Top, Y: 87, Look: Worn("system_note"), Text: $"{{{Shown}{MenuModels.SaveName}}}", Visible: Not(MenuModels.SaveCount)),
        ["actions"] = new("menu", 1, X: 170, Y: 156, Width: Px(49), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Actions, Action)),
        ["action"] = new("actions", Width: MenuSize.Fill, Height: Px(11), Look: Worn("saves_action"), Text: $"{{{Action}.{MenuModels.ActionText}}}"),
    }, "The save and load screens", FadeIn: Fade, FadeOut: Fade, Styles: InAll("menu"));

    /// <summary>What's said of the save that's shown.</summary>
    private const string Shown = MenuModels.ShownSave + ".";

    private static MenuElement Portrait(int place) => new("save", X: 6 + 55 * (place - 1), Y: 109, Width: Px(40), Height: Px(40), Image: new MenuValue<RecordId>(Shown + MenuModels.PortraitOf(place), null));

    // ---- The name entry ----------------------------------------------------------------------------------------------------

    /// <summary>How many keys the game's own menu has in a row, which the game record says.</summary>
    public const int NameColumns = 13;

    /// <summary>
    /// The name entry: the name centred at y 85 with the letter that's being chosen going between two greys, or a line where the next goes, and the keys 15 square from (60, 110), each by its row and its column, the cursor over
    /// one and its letter black. Its box is from 8 left of the keys, and from y 43 to 179 (<c>IntroMenu.ShowNameEntry</c>, <c>0x800437f8</c>).
    /// </summary>
    public static MenuRecord NamingMenu => new(Naming, MenuKind.Naming, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["menu"] = new(At: Middle, Y: -9, Width: Px(216), Height: Px(136), Look: Worn("system_box")),
        ["title"] = new("menu", At: Top, Y: 7, Image: Of(MenuImages.EnterNameTitle)),
        ["letters"] = new("menu", 1, At: Top, Y: 42, Height: Px(11), Stack: MenuStack.Row, Rows: new MenuRows(MenuModels.NameLetters, Letter)),
        // A space has no width of its own.
        ["letter"] = new("letters", MinWidth: 3, Look: Worn("naming_letter"), Text: $"{{{Letter}.{MenuModels.LetterText}}}", Visible: new MenuGate($"{Letter}.{MenuModels.LetterThere}")),
        // Where the next goes. It takes no room, so the name is centred without it.
        ["next"] = new("letters", 1, Width: Px(6), Height: Px(1), Margin: new MenuSides(Left: 1, Top: 9, Right: -7), Fill: Greys, Visible: Not($"{Letter}.{MenuModels.LetterThere}")),
        ["keys"] = new("menu", 2, X: 8, Y: 67, Width: Px(15 * NameColumns), Height: Px(60), Rows: new MenuRows(MenuModels.NameKeys, Key)),
        ["key"] = new("keys", X: new MenuValue<int>($"{Key}.{MenuModels.KeyColumn}", null, Each: 15), Y: new MenuValue<int>($"{Key}.{MenuModels.KeyRow}", null, Each: 15), Width: Px(15), Height: Px(15)),
        ["key_cursor"] = new("key", Image: Of(MenuImages.KeyCursor), Tint: Greys, Visible: new MenuGate($"{Key}.{MenuModels.Chosen}")),
        ["key_text"] = new("key", 1, At: Top, Y: 3, Look: Worn("naming_key"), Text: $"{{{Key}.{MenuModels.KeyText}}}"),
    }, "The name entry", FadeIn: Fade, FadeOut: Fade, Styles: InAll("menu"));

    private static MenuValue<Rgba> Greys => new(MenuModels.NamePulse, null, [new(0, DarkGrey), new(1, LightGrey)]);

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
}
