using System.Numerics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using static HBHT.Plugins.MenuModels;

namespace HBHT.Rom.Engine;

/// <summary>
/// The pause menu's Party tab, what's in its place and what comes up over it (<c>WidgetDollMenu</c>, docs/systems/menus.md#the-party-tabs-menus). 1.0 has their layouts only as immediates in the code that builds their
/// widgets, so these are facts: <c>DollMenuPortraits</c>, <c>WidgetHealthGold</c>, <c>DollEquipmentMenu::SetSlotCoords</c>, <c>DollMenuLists</c>, <c>SMIItem</c>, <c>SMStatItem</c>, <c>WidgetSkillInfo</c>,
/// <c>WidgetSpellEntry</c>, <c>WidgetBarter</c>, <c>WidgetMenuSpells</c>, <c>WidgetItemDetail</c>, <c>WidgetCrafting</c> and <c>WidgetMenuPrompt</c>.
/// </summary>
/// <remarks>
/// All of them are in the original's 320 × 240 frame in the middle of the screen. The windows share one page, a part, with the member shown on it, and the rows of their lists are parts too, so that a mod that has another
/// look for one of those has it in all of them.
/// </remarks>
public static class PartyMenus
{
    public static readonly RecordId Tab = Id("party"), Barter = Id("barter"), Training = Id("training"), Spoils = Id("spoils"), Details = Id("details"), Crafting = Id("crafting"), Hint = Id("hint");

    private static readonly RecordId Page = Id("party_page"), Portrait = Id("party_portrait"), List = Id("party_list"), Arrows = Id("party_arrows"), Steps = Id("party_steps"), Parchment = Id("party_parchment"),
        ItemRow = Id("party_item"), SkillRow = Id("party_skill"), StatRow = Id("party_stat"), SpellRow = Id("party_spell");

    private static readonly RecordId Row = Look("party_row"), Words = Look("party_words"), Number = Look("party_number"), Gain = Look("party_gain"), Loss = Look("party_loss"), Paper = Look("party_parchment"),
        PaperShadow = Look("party_parchment_shadow");

    private static RecordId Id(string name) => RecordId.Named(RecordTypes.Menu, name);

    private static RecordId Look(string name) => RecordId.Named(RecordTypes.MenuLook, name);

    /// <summary>The menu used for each kind.</summary>
    public static IReadOnlyDictionary<MenuKind, RecordId> Used => new Dictionary<MenuKind, RecordId>
    {
        [MenuKind.Party] = Tab, [MenuKind.Barter] = Barter, [MenuKind.Training] = Training, [MenuKind.Spoils] = Spoils, [MenuKind.Details] = Details, [MenuKind.Crafting] = Crafting, [MenuKind.Hint] = Hint,
    };

    /// <summary>All of them, the parts first.</summary>
    public static IReadOnlyList<MenuRecord> All =>
        [PagePart, PortraitPart, ListPart, ArrowsPart, StepsPart, ParchmentPart, ItemPart, SkillPart, StatPart, SpellPart, TabMenu, BarterMenu, TrainingMenu, SpoilsMenu, DetailsMenu, CraftingMenu, HintMenu];

    private static Rgba Red => new(130, 80, 80, 255);

    /// <summary>
    /// Everything is in the slim font but the numbers beside the bar, in red (<c>COLOR_RED1</c>), and the cursor's row goes from brown (<c>COLOR_BROWN2</c>) toward purple (<c>COLOR_PURPLE1</c>) and back in 19 ticks, twice as
    /// fast as the other menus' (<c>PartyMenu.ListBaseStep</c>, <c>0x80030888</c>, which steps its lists twice a frame). The parchment fades in across the 17 columns at the screen's left that the overscan hid.
    /// </summary>
    public static IReadOnlyList<MenuLookRecord> Looks =>
    [
        new(Row, "The rows of the Party tab's lists", Slim: MenuSlim.Always, Color: Red, Chosen: new MenuChosen(new Rgba(68, 42, 34, 255), Menus.Reaching(new Rgba(68, 42, 34, 255), new Rgba(151, 141, 191, 255), 20, 19, stepsATick: 2))),
        new(Words, "What else is written on the Party tab", Slim: MenuSlim.Always, Color: Red),
        new(Number, "The numbers beside the Party tab's bar, and the help", Color: Red),
        new(Gain, "What gear and spells add", Slim: MenuSlim.Always, Color: new Rgba(0, 128, 0, 255)),
        new(Loss, "What gear and spells take", Slim: MenuSlim.Always, Color: new Rgba(128, 0, 0, 255)),
        new(Paper, "The parchment of the details, shops and training", Picture: FadedIn(0)),
        new(PaperShadow, "The parchment's shadow", Picture: FadedIn(5)),
    ];

    /// <summary>A picture that's as much fainter in each of the frame's first 17 columns as that is nearer the edge.</summary>
    /// <param name="x">Where in the frame it starts.</param>
    private static PictureStyle FadedIn(int x)
    {
        const int columns = 17;
        return new(Feather: new BoxSides(Left: columns - x), Ramp: [.. Enumerable.Range(0, BoxStyle.MostSteps).Select(i => MathF.Round((x + (columns - x) * (i + 0.5f) / BoxStyle.MostSteps) / columns, 3))]);
    }

    /// <summary>
    /// What <see cref="MenuImages.PartyTabPlain"/> is made by: the Party tab's page with what's painted into it covered by plain parchment from the list's side: the portraits' frames, the silhouette and its slots in nine pieces, the bar's frame, the labels, the two rules over the
    /// list, the knotwork in three, and "Details". Each piece's source was picked for grain like the parchment round it, and nothing painted or torn is in it or a pixel round it.
    /// </summary>
    internal static readonly PlainImage.Patch[] PlainPage =
    [
        new(new(64, 35, 153, 67), 214, 140), new(new(18, 22, 66, 70), 181, 148),
        new(new(23, 70, 59, 118), 282, 143), new(new(59, 70, 94, 118), 277, 128), new(new(94, 70, 129, 118), 171, 164),
        new(new(23, 118, 59, 166), 282, 134), new(new(59, 118, 94, 166), 248, 132), new(new(94, 118, 129, 166), 167, 160),
        new(new(23, 166, 59, 213), 169, 164), new(new(59, 166, 94, 213), 184, 122), new(new(94, 166, 129, 213), 273, 155),
        new(new(218, 23, 300, 54), 236, 155), new(new(159, 29, 219, 80), 258, 135),
        new(new(153, 83, 237, 90), 189, 139), new(new(237, 83, 320, 90), 172, 155), new(new(168, 93, 311, 101), 169, 157),
        new(new(139, 97, 161, 135), 274, 153), new(new(139, 135, 161, 174), 167, 168), new(new(139, 174, 161, 212), 275, 154),
        new(new(239, 207, 295, 221), 246, 186),
    ];

    // ---- What they're made of ----------------------------------------------------------------------------------------------

    private static MenuSize All100 => MenuSize.Percent(100);
    private static MenuSize Fill => MenuSize.Fill;
    private static MenuSize Px(int pixels) => MenuSize.Pixels(pixels);
    private static MenuValue<RecordId> Of(RecordId image) => new(null, image);
    private static MenuValue<RecordId> From(string bind) => new(bind, null);
    private static MenuValue<MenuGiven> By(string bind) => new(bind, null);
    private static MenuValue<MenuGiven> Told(MenuGiven given) => new(null, given);
    private static string Said(string name) => $"{{{name}}}";
    private static MenuGate Is(string bind, params string[] those) => new(bind, Is: those);
    private static MenuGate Not(string bind) => new(bind, Inverted: true);

    /// <summary>How long the header takes to change over (<c>PartyMenu.PortraitsChange</c>, <c>0x8003b3cc</c>), and a list to slide past its own width (<c>PartyMenu.ListsSlide</c>, <c>0x80031620</c>).</summary>
    private const int Header = 15, Slide = 20, ListWidth = 140;

    private static MenuChange Fades(params string[] on) => new(on, Header);

    // A page on moves the lists right.
    private static MenuChange Slides => new([ShownListNumber], Slide, MenuChangeHow.Slide, X: -ListWidth);

    private static MenuParameter Asked(MenuValueKind kind, string label, MenuGiven? otherwise = null, bool moves = false) => new(kind, label, otherwise, moves);

    /// <summary>
    /// The page they're on, with the member shown at its top: their name, the icons of their aspect and school, their health with its bar, their level and the party's gold. What's in its slot is in the frame too. A click past
    /// either side of the page is one on the tab there.
    /// </summary>
    private static MenuRecord PagePart => new(Page, MenuKind.Part, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["window"] = new(Width: All100, Height: All100),
        ["sides"] = new("window", At: new Vector2(0, 0.5f), Width: All100, Height: Px(180), Stack: MenuStack.Row),
        ["side_before"] = new("sides", Width: Fill, Height: All100, Press: "before"),
        ["side_between"] = new("sides", 1, Width: Px(320), Height: All100),
        ["side_after"] = new("sides", 2, Width: Fill, Height: All100, Press: "after"),
        ["page"] = new("window", 1, At: new Vector2(0.5f, 0.5f), Width: Px(320), Height: Px(240), Image: Of(MenuImages.PartyTab)),
        ["name"] = new("page", X: 69, Y: 28, Ease: MenuEase.InOut, Change: Fades("number"), Look: Words, Text: "{name}"),
        ["icons"] = new("page", 1, X: 22, Y: 70, Stack: MenuStack.Row),
        ["aspect"] = new("icons", Margin: new MenuSides(Right: 2), Ease: MenuEase.InOut, Change: Fades("aspect"), Visible: new MenuGate("aspect"), Image: From("aspect")),
        ["school"] = new("icons", 1, Ease: MenuEase.InOut, Change: Fades("school"), Image: From("school")),
        ["bar"] = new("page", 2, X: 220, Y: 27, Width: Px(80), Height: Px(10)),
        ["bar_left"] = new("bar", Width: new MenuValue<MenuSize>("health", null, [new(0, MenuSize.Percent(0)), new(1, All100)]), Height: All100, Glide: Header, Ease: MenuEase.InOut, Clip: new MenuClipping()),
        ["bar_whole"] = new("bar_left", Width: Px(80), Height: Px(10), Image: Of(MenuImages.HealthBar)),
        ["numbers"] = new("page", 3, X: 223, Y: 41, Ease: MenuEase.InOut, Change: Fades("changes")),
        ["hit_points"] = new("numbers", Look: Number, Text: "{health_now}"),
        ["most_hit_points"] = new("numbers", 1, X: 32, Look: Number, Text: "{health_most}"),
        ["level"] = new("numbers", 2, Y: 14, Look: Number, Text: "{level}"),
        ["gold"] = new("page", 4, X: 223, Y: 69, Look: Number, Text: "{gold}"),
        ["inside"] = new("page", 5, Width: All100, Height: All100, Slot: true),
        // Beside the tab that's open, it all fades into its paper, what's painted on that too.
        ["veil"] = new("page", 6, Opacity: new MenuValue<float>("veil", null), Image: Of(MenuImages.PartyTabPlain)),
    }, "The page of the Party tab and what's in its place, with the member shown", Parameters: new Dictionary<string, MenuParameter>
    {
        ["name"] = Asked(MenuValueKind.Text, "The member's name"), ["number"] = Asked(MenuValueKind.Number, "Which member it is"), ["aspect"] = Asked(MenuValueKind.Image, "Their aspect's icon"),
        ["school"] = Asked(MenuValueKind.Image, "Their school's icon"), ["health"] = Asked(MenuValueKind.Measure, "How much of their health they have, from 0 to 1"),
        ["health_now"] = Asked(MenuValueKind.Number, "Their hit points"), ["health_most"] = Asked(MenuValueKind.Number, "The most they can have"), ["level"] = Asked(MenuValueKind.Number, "Their level"),
        ["changes"] = Asked(MenuValueKind.Number, "How many times those numbers have changed over"), ["gold"] = Asked(MenuValueKind.Number, "The party's gold"),
        ["veil"] = Asked(MenuValueKind.Measure, "How far it has faded into its paper, from 0 to 1", 0f, moves: true),
        ["before"] = Asked(MenuValueKind.Command, "What a click past its left side does"), ["after"] = Asked(MenuValueKind.Command, "What a click past its right side does"),
    });

    /// <summary>Someone's portrait in the frames that are painted on the page, which goes to its next one as another member is shown.</summary>
    private static MenuRecord PortraitPart => new(Portrait, MenuKind.Part, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["portrait"] = new(X: At(22, 67, 96, 125), Y: At(26, 39, 39, 39), Width: Across, Height: Across, Glide: Header, Ease: MenuEase.InOut, Press: "press", Image: From("portrait")),
    }, "A portrait at the top of the Party tab", Parameters: new Dictionary<string, MenuParameter>
    {
        ["portrait"] = Asked(MenuValueKind.Image, "The portrait"), ["place"] = Asked(MenuValueKind.Number, "Which of the frames it's in: 0 is the large one"), ["press"] = Asked(MenuValueKind.Command, "What a click on it does"),
    });

    private static MenuValue<MenuSize> Across => new("place", null, [new(0, Px(40)), new(1, Px(24))]);

    private static MenuValue<int> At(params int[] places) => new("place", null, [.. places.Select((p, i) => new MenuStop<int>(i, p))]);

    /// <summary>The arrows over a list that say there's more of it, 15 in from its sides and 13 above it (<c>WidgetScrollArrows</c>).</summary>
    private static MenuRecord ArrowsPart => new(Arrows, MenuKind.Part, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["above"] = new(X: 15, Image: Of(MenuImages.ScrollUp), Tint: Pale, Visible: new MenuGate("more_above")),
        ["below"] = new(At: new Vector2(1, 0), Pivot: new Vector2(0, 0), X: -15, Image: Of(MenuImages.ScrollDown), Tint: Pale, Visible: new MenuGate("more_below")),
    }, "The arrows over a list of the Party tab's", Parameters: More);

    private static Rgba Pale => new(225, 225, 225, 255);

    private static Dictionary<string, MenuParameter> More => new()
    {
        ["more_above"] = Asked(MenuValueKind.Flag, "Whether there are rows above those in sight"), ["more_below"] = Asked(MenuValueKind.Flag, "Whether there are rows below them"),
    };

    /// <summary>One of the lists on the right, with its title over it, centred on x 230 by the original's halves, which go to the right where the picture's an odd number wide.</summary>
    private static MenuRecord ListPart => new(List, MenuKind.Part, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["list"] = new(Width: Px(ListWidth), Height: Px(128)),
        ["title_room"] = new("list", Y: 3, Width: Px(ListWidth + 1)),
        ["title"] = new("title_room", At: new Vector2(0.5f, 0), Image: From("title")),
        ["arrows"] = new("list", 1, Y: 10, Width: Px(ListWidth), Menu: Arrows, With: new Dictionary<string, MenuValue<MenuGiven>> { ["more_above"] = By("more_above"), ["more_below"] = By("more_below") }),
        ["rows"] = new("list", 2, Y: 23, Width: Px(ListWidth), Height: Px(105), Slot: true),
    }, "A list of the Party tab's", Parameters: new Dictionary<string, MenuParameter>(More) { ["title"] = Asked(MenuValueKind.Image, "Its title") });

    /// <summary>The arrows either side of a list's title that open the list before it and the next, which show while the mouse is used. A click on that half of the title does the same.</summary>
    private static MenuRecord StepsPart => new(Steps, MenuKind.Part, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["steps"] = new(Width: Px(141), Height: Px(21)),
        ["left"] = new("steps", Width: Px(68), Height: Px(21), Press: "left"),
        ["left_arrow"] = new("left", X: 3, Y: 8, Shift: new MenuShift(0.5f, 0.5f), Image: Of(MenuImages.ScrollUp), Turn: -90, Tint: Pale, Visible: new MenuGate("shown")),
        ["right"] = new("steps", 1, X: 68, Width: Px(73), Height: Px(21), Press: "right"),
        ["right_arrow"] = new("right", X: 64, Y: 8, Shift: new MenuShift(0.5f, 0.5f), Image: Of(MenuImages.ScrollDown), Turn: -90, Tint: Pale, Visible: new MenuGate("shown")),
    }, "The arrows that change the Party tab's list", Parameters: new Dictionary<string, MenuParameter>
    {
        ["shown"] = Asked(MenuValueKind.Flag, "Whether they show"), ["left"] = Asked(MenuValueKind.Command, "What a click on the left one does"), ["right"] = Asked(MenuValueKind.Command, "What a click on the right one does"),
    });

    /// <summary>The parchment that's over the silhouette, with its shadow (<c>WidgetItemDetail</c>).</summary>
    private static MenuRecord ParchmentPart => new(Parchment, MenuKind.Part, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["shadow"] = new(X: 5, Y: 2, Look: PaperShadow, Image: Of(MenuImages.ParchmentShadow)),
        ["parchment"] = new(null, 1, Look: Paper, Image: Of(MenuImages.Parchment)),
    }, "The parchment of the details, shops and training");

    private static MenuElement InRow(int order, int x, int size, string image) => new("row", order, X: x, Width: Px(size), Height: Px(size), Image: From(image));

    /// <summary>An item in a list: its wearer's portrait, its icon, how many there are, and its name.</summary>
    private static MenuRecord ItemPart => new(ItemRow, MenuKind.Part, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["row"] = new(Width: All100, Height: Px(13)),
        ["wearer"] = InRow(0, 0, 12, "wearer"),
        ["icon"] = InRow(1, 13, 12, "icon"),
        ["count"] = new("row", 2, X: 26, Look: Words, Text: "{count}", Visible: new MenuGate("count")),
        ["name"] = new("row", 3, Width: Fill, Margin: new MenuSides(Left: 42), Look: Row, Text: "{name}", Ellipsis: true, Visible: new MenuGate("count")),
        ["name_alone"] = new("row", 4, Width: Fill, Margin: new MenuSides(Left: 30), Look: Row, Text: "{name}", Ellipsis: true, Visible: Not("count")),
    }, "An item in a list", Parameters: new Dictionary<string, MenuParameter>
    {
        ["name"] = Asked(MenuValueKind.Text, "Its name"), ["icon"] = Asked(MenuValueKind.Image, "Its icon"), ["count"] = Asked(MenuValueKind.Number, "How many there are, or 0 to say nothing of it", 0f),
        ["wearer"] = Asked(MenuValueKind.Image, "The portrait of whoever wears it"),
    });

    /// <summary>
    /// A name with a number after it, and what gear and spells make of that. They're in columns, but a name that's too long for its own moves the numbers right, and is cut short where there's no more room.
    /// </summary>
    /// <param name="nameAt">Where the name starts.</param>
    /// <param name="changeAt">How far after the number's column, which is at 79, the change's is.</param>
    private static Dictionary<string, MenuElement> NumberRow(int height, int nameAt, int changeAt) => new()
    {
        ["row"] = new(Width: All100, Height: Px(height), Stack: MenuStack.Row, Padding: new MenuSides(Left: nameAt, Right: 4)),
        ["name"] = new("row", MinWidth: 75 - nameAt, Margin: new MenuSides(Right: 4), Look: Row, Text: "{name}", Ellipsis: true),
        ["numbers"] = new("row", 1),
        ["value"] = new("numbers", Look: Words, Text: "{value}"),
        ["gain"] = new("numbers", 1, Margin: new MenuSides(Left: changeAt), Look: Gain, Text: "(+{change})", Visible: new MenuGate("raised")),
        ["loss"] = new("numbers", 2, Margin: new MenuSides(Left: changeAt), Look: Loss, Text: "({change})", Visible: new MenuGate("lowered")),
    };

    private static Dictionary<string, MenuParameter> Numbered => new()
    {
        ["name"] = Asked(MenuValueKind.Text, "Its name"), ["value"] = Asked(MenuValueKind.Number, "What it is by itself"), ["change"] = Asked(MenuValueKind.Number, "How much gear and spells add to it", 0f),
        ["raised"] = Asked(MenuValueKind.Flag, "Whether they add to it", false), ["lowered"] = Asked(MenuValueKind.Flag, "Whether they take from it", false),
    };

    private static MenuRecord StatPart => new(StatRow, MenuKind.Part, MenuResolution.Lines, NumberRow(11, 0, 21), "A stat in a list", Parameters: Numbered);

    private static MenuRecord SkillPart => new(SkillRow, MenuKind.Part, MenuResolution.Lines, new Dictionary<string, MenuElement>(NumberRow(13, 12, 16))
    {
        ["whole"] = new(Width: All100, Height: Px(13)),
        ["row"] = NumberRow(13, 12, 16)["row"] with { Parent = "whole" },
        ["icon"] = new("whole", 1, Image: From("icon")),
    }, "A skill in a list", Parameters: new Dictionary<string, MenuParameter>(Numbered) { ["icon"] = Asked(MenuValueKind.Image, "Its icon") });

    private static MenuRecord SpellPart => new(SpellRow, MenuKind.Part, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["row"] = new(Width: All100, Height: Px(13)),
        ["aspect"] = new("row", Image: From("aspect")),
        ["school"] = new("row", 1, X: 12, Image: From("school")),
        ["icon"] = new("row", 2, X: 24, Image: From("icon")),
        ["rank"] = new("row", 3, X: 36, Look: Words, Text: "{rank}"),
        ["name"] = new("row", 4, Width: Fill, Margin: new MenuSides(Left: 50), Look: Row, Text: "{name}", Ellipsis: true),
    }, "A spell in a list", Parameters: new Dictionary<string, MenuParameter>
    {
        ["name"] = Asked(MenuValueKind.Text, "Its name"), ["rank"] = Asked(MenuValueKind.Number, "Their rank of it"), ["icon"] = Asked(MenuValueKind.Image, "Its icon"),
        ["aspect"] = Asked(MenuValueKind.Image, "The icon of the aspect it needs"), ["school"] = Asked(MenuValueKind.Image, "Its school's icon"),
    });

    // ---- The windows -------------------------------------------------------------------------------------------------------

    /// <summary>A window on the page: that, with the member shown, and the party's portraits, which are a list and so the window's own.</summary>
    /// <param name="its">What's in it, in <c>window</c>, which fades by itself after a battle.</param>
    private static MenuRecord Window(RecordId id, MenuKind kind, string label, Dictionary<string, MenuElement> its)
    {
        const string page = "page";
        var elements = new Dictionary<string, MenuElement>
        {
            [page] = new(Width: All100, Height: All100, Menu: Page, With: new Dictionary<string, MenuValue<MenuGiven>>
            {
                ["name"] = By(Member + MemberName), ["number"] = By(Member + MemberNumber), ["aspect"] = By(Member + MemberAspect), ["school"] = By(Member + MemberSchool), ["health"] = By(Member + MemberHealth),
                ["health_now"] = By(Member + MemberHealthNow), ["health_most"] = By(Member + MemberHealthMost), ["level"] = By(Member + MemberLevel), ["changes"] = By(Member + MemberChanges), ["gold"] = By(Gold),
                ["veil"] = By(Veil), ["before"] = Told(TabPrevious), ["after"] = Told(TabNext),
            }),
            // Neither it nor its rows have room of their own, so that each is placed from the page's corner, and none of it is in the way of what's under it.
            ["party"] = new(page, Width: Px(0), Height: Px(0), Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.Party, "one")),
            ["party_one"] = new("party", Width: Px(0), Height: Px(0)),
            ["portrait"] = new("party_one", Menu: Portrait, With: new Dictionary<string, MenuValue<MenuGiven>>
            {
                ["portrait"] = By($"one.{MemberPortrait}"), ["place"] = By($"one.{MemberPlace}"), ["press"] = Told(ShowsMember),
            }),
            ["window"] = new(page, 1, Width: All100, Height: All100, Opacity: new MenuValue<float>(WindowOpacity, null)),
        };
        foreach (var (name, element) in its)
            elements.Add(name, element);
        return new(id, kind, MenuResolution.Lines, elements, label, Styles: Menus.Styles.ToDictionary(s => s.Id, s => new MenuInStyle(s.Lines, page)));
    }

    /// <summary>The member's lists, each on a page of its own, which slide by as another opens, cut off at the lists' sides.</summary>
    /// <param name="names">Those that the window has, as its <c>list</c> has them.</param>
    private static Dictionary<string, MenuElement> Lists(params string[] names)
    {
        var elements = new Dictionary<string, MenuElement>
        {
            ["lists"] = new("window", X: 160, Y: 78, Width: Px(ListWidth), Height: Px(128), Clip: new MenuClipping()),
            ["open_list"] = new("lists", Width: All100, Height: All100, Ease: MenuEase.InOut, Change: Slides),
            ["steps"] = new("window", 9, X: 162, Y: 79, Menu: Steps, With: new Dictionary<string, MenuValue<MenuGiven>> { ["shown"] = By(Mouse), ["left"] = Told(ListNext), ["right"] = Told(ListPrevious) }),
        };
        foreach (var name in names)
        {
            var (list, title) = name switch
            {
                "Inventory" => (Items, MenuImages.InventoryTitle), "Spells" => (Spells, MenuImages.SpellsTitle), "Skills" => (Skills, MenuImages.SkillsTitle), _ => (Stats, MenuImages.StatsTitle),
            };
            elements[$"{list}_list"] = Titled("open_list", 0, title, list) with { Visible = Is(ShownList, name) };
            foreach (var (row, element) in RowsOf(list, $"{list}_list"))
                elements[row] = element;
        }
        if (names.Contains("Stats"))
        {
            elements["experience"] = new("stats_list", 1, Y: 70, Width: All100, Stack: MenuStack.Column, Rows: new MenuRows(Experience, "line"));
            elements["experience_line"] = new("experience", Width: All100, Stack: MenuStack.Row);
            // As wide as the first of them, whose number the rest are under.
            elements["experience_label"] = new("experience_line", Width: Px(74), Look: Words, Text: Said($"line.{RowLabel}"));
            elements["experience_value"] = new("experience_line", 1, Look: Words, Text: Said($"line.{RowValue}"));
        }
        return elements;
    }

    private static MenuElement Titled(string parent, int order, RecordId title, string list) => new(parent, order, Menu: List, With: new Dictionary<string, MenuValue<MenuGiven>>
    {
        ["title"] = Told(title.ToString()), ["more_above"] = By($"{list}.{Above}"), ["more_below"] = By($"{list}.{Below}"),
    });

    /// <summary>A list's rows, as many as there's room for: eight 13 apart, or the stats' six 11 apart with the experience under them.</summary>
    /// <param name="name">What the element that has them is called, where that isn't the list's own name.</param>
    private static Dictionary<string, MenuElement> RowsOf(string list, string parent, string? name = null, int height = 104)
    {
        name ??= list;
        var (one, part, told) = list switch
        {
            Items or Pile => ("item", ItemRow, new[] { ("name", RowName), ("icon", RowIcon), ("count", ItemCount), ("wearer", ItemWearer) }),
            Skills or TaughtSkills => ("skill", SkillRow, [("name", RowName), ("icon", RowIcon), .. Numbers]),
            Stats => ("stat", StatRow, [("name", RowName), .. Numbers]),
            _ => ("spell", SpellRow, [("name", RowName), ("icon", RowIcon), ("rank", SpellRank), ("aspect", SpellAspect), ("school", SpellSchool)]),
        };
        var isStats = list == Stats;
        return new()
        {
            [name] = new(parent, Width: All100, Height: Px(isStats ? 66 : height), Stack: MenuStack.Column, Rows: new MenuRows(list, one), Scroll: new MenuScroll(Step: isStats ? 11 : 13)),
            [$"{name}_row"] = new(name, Width: All100, Menu: part, With: told.ToDictionary(t => t.Item1, t => By($"{one}.{t.Item2}"))),
        };
    }

    private static (string, string)[] Numbers => [("value", RowValue), ("change", RowChange), ("raised", RowRaised), ("lowered", RowLowered)];

    private static Dictionary<string, MenuElement> With(params Dictionary<string, MenuElement>[] those) => those.SelectMany(t => t).ToDictionary(t => t.Key, t => t.Value);

    /// <summary>Where the silhouette's slots are, from its corner (<c>DollEquipmentMenu::SetSlotCoords</c>). The shield's is level with the first scroll's, as its frame painted into the page is and the original shows.</summary>
    private static readonly (int X, int Y)[] SlotPlaces =
        [(10, 47), (10, 66), (10, 85), (40, 2), (40, 24), (30, 43), (50, 43), (40, 62), (40, 120), (70, 47), (70, 66), (70, 85), (90, 47), (90, 66), (90, 85)];

    /// <summary>The Party tab: what the member wears over the silhouette, and their lists. The arrow under the knotwork goes to the tabs beside it, and in a battle to the one there is.</summary>
    private static MenuRecord TabMenu => Window(Tab, MenuKind.Party, "The Party tab", With(Lists("Inventory", "Spells", "Skills", "Stats"), new Dictionary<string, MenuElement>
    {
        ["worn"] = new("window", 1, X: 18, Y: 72, Width: Px(114), Height: Px(142)),
        ["tab_arrows"] = new("window", 2, X: 124, Y: 204, Width: Px(51), Height: Px(14), Visible: Not(InBattle)),
        ["tab_arrows_picture"] = new("tab_arrows", X: 2, Y: 3, Image: Of(MenuImages.SliderBoth), Tint: Red),
        ["tab_before"] = new("tab_arrows", 1, Width: Px(25), Height: All100, Press: TabPrevious),
        ["tab_after"] = new("tab_arrows", 2, X: 25, Width: Px(26), Height: All100, Press: TabNext),
        ["battle_arrow"] = new("window", 3, X: 124, Y: 204, Width: Px(40), Height: Px(14), Visible: new MenuGate(InBattle), Press: TabPrevious),
        ["battle_arrow_picture"] = new("battle_arrow", X: 2, Y: 3, Image: Of(MenuImages.SliderLeft), Tint: Red),
    }, Slots.Select((slot, i) => (slot, i)).ToDictionary(s => s.slot, s => new MenuElement("worn", s.i, X: SlotPlaces[s.i].X, Y: SlotPlaces[s.i].Y, Width: Px(16), Height: Px(16), Ease: MenuEase.InOut,
        Change: Fades($"{Member}{Worn}{s.slot}{WornChanges}"), Image: new MenuValue<RecordId>($"{Member}{Worn}{s.slot}", MenuImages.EmptySlots[s.i])))));

    /// <summary>What's at the left of the windows in the tab's place: the parchment, and a title whose foot is at a height, centred on x 90.</summary>
    private static Dictionary<string, MenuElement> OnParchment(int foot, params (RecordId Title, MenuGate? When)[] titles) => new Dictionary<string, MenuElement>
    {
        ["parchment"] = new("window", 2, Y: 58, Menu: Parchment),
        ["title_room"] = new("window", 3, X: 20, Y: foot - 25, Width: Px(ListWidth + 1), Height: Px(25)),
    }.Concat(titles.Select((t, i) => KeyValuePair.Create(i == 0 ? "title" : $"title_{i + 1}", new MenuElement("title_room", At: new Vector2(0.5f, 1), Image: Of(t.Title), Visible: t.When)))).ToDictionary();

    /// <summary>The lists drawn after the parchment, over its shadow, where what a battle came to has them.</summary>
    private static Dictionary<string, MenuElement> OverParchment(Dictionary<string, MenuElement> lists)
    {
        lists["lists"] = lists["lists"] with { Order = 6 };
        return lists;
    }

    private static MenuElement Line(int y, string text, int x = 30, int order = 5) => new("window", order, X: x, Y: y, Look: Words, Text: Said(text));

    /// <summary>The loot's window and shops (<c>WidgetBarter</c>): the pile on the parchment, and the party's inventory beside it, with the cursor in one or the other.</summary>
    private static MenuRecord BarterMenu => Window(Barter, MenuKind.Barter, "Loot, and shops", With(new Dictionary<string, MenuElement>
    {
        ["carried"] = Titled("window", 0, MenuImages.InventoryTitle, Items) with { X = 160, Y = 78, Visible = Not(Shop) },
        ["sold"] = Titled("window", 1, MenuImages.SellTitle, Items) with { X = 160, Y = 78, Visible = new MenuGate(Shop) },
    }, RowsOf(Items, "carried"), RowsOf(Items, "sold", "items_to_sell"), OnParchment(85, (MenuImages.TreasureTitle, Not(Shop)), (MenuImages.BuyTitle, new MenuGate(Shop))), new Dictionary<string, MenuElement>
    {
        ["pile_arrows"] = ArrowsOver("window", 4, Pile) with { X = 20, Y = 75, Width = Px(137) },
        ["pile_room"] = new("window", 5, X: 20, Y: 88, Width: Px(137), Height: Px(78)),
        ["summary"] = Line(169, Summary),
    }, RowsOf(Pile, "pile_room", height: 78)));

    private static MenuElement ArrowsOver(string parent, int order, string list) => new(parent, order, Menu: Arrows, With: new Dictionary<string, MenuValue<MenuGiven>>
    {
        ["more_above"] = By($"{list}.{Above}"), ["more_below"] = By($"{list}.{Below}"),
    });

    /// <summary>
    /// Training (<c>WidgetMenuSpells</c>): the trainer's list on the parchment, over the member's, and both slide together (<c>TrainingMenu.ChangeList</c>, <c>0x800323D4</c>). Under it is what the row costs, in lines
    /// that are as far apart as the main font's.
    /// </summary>
    private static MenuRecord TrainingMenu => Window(Training, MenuKind.Training, "Training", With(Lists("Skills", "Spells"), OnParchment(86, (MenuImages.TrainTitle, null)), new Dictionary<string, MenuElement>
    {
        // Cut off across, and not above, as its arrows are over its rows.
        ["taught"] = new("window", 4, X: 20, Y: 75, Width: Px(137), Height: Px(91), Clip: new MenuClipping()),
        ["open_taught"] = new("taught", Width: All100, Height: All100, Ease: MenuEase.InOut, Change: Slides),
        ["taught_skills_list"] = new("open_taught", Width: All100, Height: All100, Padding: new MenuSides(Top: 13), Visible: Is(ShownList, "Skills")),
        ["taught_skills_arrows"] = ArrowsOver("taught_skills_list", 0, TaughtSkills) with { Y = -13, Width = All100 },
        ["taught_spells_list"] = new("open_taught", Width: All100, Height: All100, Padding: new MenuSides(Top: 13), Visible: Is(ShownList, "Spells")),
        ["taught_spells_arrows"] = ArrowsOver("taught_spells_list", 0, TaughtSpells) with { Y = -13, Width = All100 },
        ["cost_experience"] = Line(169, CostExperience), ["cost_remaining"] = Line(180, CostRemaining), ["cost_gold"] = Line(191, CostGold),
    }, RowsOf(TaughtSkills, "taught_skills_list", "taught_skills", 78), RowsOf(TaughtSpells, "taught_spells_list", "taught_spells", 78)));

    /// <summary>
    /// What a battle came to (<c>PartyMenu.ListsCreate</c>, <c>0x80030C50</c>): what each member earned, and who gained a level, which starts 4 under that as the main font has it, as the original measures it so, though all of
    /// it is in the slim one; and what the row costs.
    /// </summary>
    private static MenuRecord SpoilsMenu => Window(Spoils, MenuKind.Spoils, "What a battle came to", With(OverParchment(Lists("Spells", "Skills", "Stats")), OnParchment(88, (MenuImages.TrainTitle, null)), new Dictionary<string, MenuElement>
    {
        ["news"] = new("window", 4, X: 20, Y: 92, Width: Px(135), Stack: MenuStack.Column),
        ["earned"] = new("news", Width: Px(130), Margin: new MenuSides(Bottom: 4)),
        ["earned_room"] = new("earned", Width: All100, Opacity: 0, Look: Number, Text: Said(Earned), Wrap: true),
        ["earned_words"] = new("earned", 1, Width: All100, Look: Words, Text: Said(Earned), Wrap: true),
        ["levelled"] = new("news", 1, Width: All100, Stack: MenuStack.Column, Rows: new MenuRows(Levelled, "gain")),
        ["levelled_words"] = new("levelled", Width: All100, Look: Words, Text: Said($"gain.{RowText}"), Wrap: true),
        ["cost_experience"] = Line(186, CostExperience, 20), ["cost_remaining"] = Line(197, CostRemaining, 20),
    }));

    // ---- What comes up over them -------------------------------------------------------------------------------------------

    /// <summary>A menu on the parchment, over whichever window it is. It fades as the other menus do, or is there at once if that's 0.</summary>
    private static MenuRecord Over(RecordId id, MenuKind kind, string label, Dictionary<string, MenuElement> its, int fade = 5)
    {
        var elements = new Dictionary<string, MenuElement>
        {
            ["frame"] = new(At: new Vector2(0.5f, 0.5f), Width: Px(320), Height: Px(240)),
            ["parchment"] = new("frame", Y: 58, Menu: Parchment),
        };
        foreach (var (name, element) in its)
            elements.Add(name, element);
        MenuValue<int>? ticks = fade > 0 ? fade : null;
        return new(id, kind, MenuResolution.Lines, elements, label, FadeIn: ticks, FadeOut: ticks, Styles: Menus.Styles.ToDictionary(s => s.Id, s => new MenuInStyle(s.Lines, "frame")));
    }

    /// <summary>
    /// C-down's details (<c>WidgetItemDetail</c>): the icon and the name, level with its foot, the lines under them, and what a spell needs or armor comes to, pinned near the parchment's foot.
    /// </summary>
    private static MenuRecord DetailsMenu => Over(Details, MenuKind.Details, "What there is to say of a row", With(new Dictionary<string, MenuElement>
    {
        ["about"] = new("frame", 1, X: 23, Y: 70, Width: Px(126), Stack: MenuStack.Column),
        ["heading"] = new("about", Width: All100, Stack: MenuStack.Row, Align: new Vector2(0, 1), Margin: new MenuSides(Bottom: 6), Visible: new MenuGate(AboutIcon)),
        ["icon"] = new("heading", Image: From(AboutIcon)),
        ["name"] = new("heading", 1, Width: Fill, Margin: new MenuSides(Left: 2, Bottom: -2), Look: Words, Text: Said(AboutName), Ellipsis: true),
        ["needs_place"] = new("frame", 2, X: 23, Y: 187, Width: Px(126)),
        ["totals_place"] = new("frame", 3, At: new Vector2(0, 1), X: 23, Y: -27, Width: Px(126)),
    }, LinesOf(MenuModels.Lines, "about", 1), LinesOf(MenuModels.Needs, "needs_place", 0), LinesOf(Totals, "totals_place", 0)));

    /// <summary>The details' lines: words with a number at the right, or a description that wraps.</summary>
    private static Dictionary<string, MenuElement> LinesOf(string list, string parent, int order) => new()
    {
        [list] = new(parent, order, Width: All100, Stack: MenuStack.Column, Rows: new MenuRows(list, "line")),
        [$"{list}_description"] = new(list, Width: All100, Look: Words, Text: Said($"line.{RowText}"), Wrap: true, Visible: new MenuGate($"line.{LineWraps}")),
        [$"{list}_line"] = new(list, 1, Width: All100, Height: Px(11), Stack: MenuStack.Row, Visible: Not($"line.{LineWraps}")),
        [$"{list}_indent"] = new($"{list}_line", 0, Width: Px(16), Visible: new MenuGate($"line.{LineIndented}")),
        [$"{list}_words"] = new($"{list}_line", 1, Look: Words, Text: Said($"line.{RowText}"), Ellipsis: true),
        [$"{list}_icon"] = new($"{list}_line", 2, Width: Px(9), Height: Px(9), Margin: new MenuSides(Right: 2), Image: From($"line.{RowIcon}"), Visible: new MenuGate($"line.{RowIcon}")),
        [$"{list}_subject"] = new($"{list}_line", 3, Look: Words, Text: Said($"line.{LineSubject}"), Visible: new MenuGate($"line.{LineSubject}")),
        [$"{list}_between"] = new($"{list}_line", 4, Width: Fill),
        [$"{list}_value"] = new($"{list}_line", 5, Margin: new MenuSides(Left: 4), Look: Words, Text: Said($"line.{RowValue}"), Visible: new MenuGate($"line.{RowValue}")),
        [$"{list}_total"] = new($"{list}_line", 6, Visible: new MenuGate($"line.{LineTotal}")),
        [$"{list}_total_raised"] = new($"{list}_total", Look: Gain, Text: Said($"line.{LineTotal}"), Visible: new MenuGate($"line.{RowRaised}")),
        [$"{list}_total_lowered"] = new($"{list}_total", Look: Loss, Text: Said($"line.{LineTotal}"), Visible: new MenuGate($"line.{RowLowered}")),
        [$"{list}_total_same"] = new($"{list}_total_neither", Look: Words, Text: Said($"line.{LineTotal}"), Visible: Not($"line.{RowLowered}")),
        [$"{list}_total_neither"] = new($"{list}_total", Visible: Not($"line.{RowRaised}")),
        // It sits 2 higher than the words.
        [$"{list}_aspect"] = new($"{list}_line", 7, Y: -2, Image: From($"line.{SpellAspect}")),
    };

    /// <summary>
    /// A skill's popup (<c>WidgetCrafting</c>): its title over what there is to choose from. The original measures the title as it builds the popup, in the main font, and draws it in the slim one. A member's row is their
    /// portrait's 25 in the original, so that the portraits touch and the next name is 2 over the health; the port leaves 3 between them, the user's choice.
    /// </summary>
    private static MenuRecord CraftingMenu => Over(Crafting, MenuKind.Crafting, "A skill's popup", new Dictionary<string, MenuElement>
    {
        ["title_room"] = new("frame", 1, X: 23, Y: 70, Width: Px(141)),
        ["title"] = new("title_room", At: new Vector2(0.5f, 0), MaxWidth: 126),
        ["title_width"] = new("title", Opacity: 0, Look: Number, Text: Said(CraftingTitle)),
        ["title_words"] = new("title", 1, Look: Words, Text: Said(CraftingTitle), Ellipsis: true),
        ["choices"] = new("frame", 2, X: 23, Y: 81, Width: Px(126), Height: new MenuValue<MenuSize>(null, Px(110)), Stack: MenuStack.Column, Rows: new MenuRows(CraftingRows, "choice"), Scroll: new MenuScroll(Step: 11),
            Visible: Is(CraftingTask, "Armor", "Actions", "Stats")),
        ["choice"] = new("choices", Width: All100, Height: Px(11), Look: Row, Text: Said($"choice.{RowText}"), Ellipsis: true),
        // A row more of the potions'.
        ["potions"] = new("frame", 2, X: 23, Y: 81, Width: Px(126), Height: Px(121), Stack: MenuStack.Column, Rows: new MenuRows(CraftingRows, "choice"), Scroll: new MenuScroll(Step: 11), Visible: Is(CraftingTask, "Potions")),
        ["potion"] = new("potions", Width: All100, Height: Px(11), Look: Row, Text: Said($"choice.{RowText}"), Ellipsis: true),
        ["members"] = new("frame", 2, X: 23, Y: 81, Width: Px(140), Height: Px(112), Stack: MenuStack.Column, Rows: new MenuRows(CraftingRows, "choice"), Scroll: new MenuScroll(Step: 28), Visible: Is(CraftingTask, "Members")),
        ["one"] = new("members", Width: All100, Height: Px(28)),
        ["one_portrait"] = new("one", Width: Px(25), Height: Px(25), Image: From($"choice.{RowPortrait}")),
        ["one_name"] = new("one", 1, X: 27, Look: Row, Text: Said($"choice.{RowText}")),
        ["one_health"] = new("one", 2, X: 25, Y: 16, Look: Row, Text: Said($"choice.{RowHealth}")),
    });

    /// <summary>The help at the first potion and the first spell (<c>WidgetMenuPrompt</c>), in the main font, which is there at once and gone at a press.</summary>
    private static MenuRecord HintMenu => Over(Hint, MenuKind.Hint, "Help on the parchment", new Dictionary<string, MenuElement>
    {
        ["words"] = new("frame", 1, X: 23, Y: 70, Width: Px(126), Look: Number, Text: Said(HintText), Wrap: true),
    }, fade: 0);
}
