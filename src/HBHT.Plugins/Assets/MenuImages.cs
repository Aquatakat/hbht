namespace HBHT.Plugins.Assets;

/// <summary>
/// The images the game's own code draws by their IDs, which no record need name (docs/formats/code-tables.md#assets-the-code-names): the menus', the trek HUD's, the battle screen's, the popups' and the
/// title screen's. Each is named here alone, with what it is, which the editor shows and finds it by (<see cref="Of"/>).
/// </summary>
/// <remarks>It's down here, under the core that draws with them, so that whatever reads plugins can say what they are.</remarks>
public static class MenuImages
{
    // Before the rest, which fill it.
    private static readonly Dictionary<RecordId, string> Said = [];

    /// <summary>What an image the code draws is, "Party tab's parchment", or null for any other.</summary>
    public static string? Of(RecordId image) => Said.GetValueOrDefault(image);

    /// <summary>Every image the code draws.</summary>
    public static IReadOnlyCollection<RecordId> All => Said.Keys;

    // ---- The pause menu --------------------------------------------------------------------------------------------------

    /// <summary>The Party tab's parchment, with the silhouette, frames and labels painted in.</summary>
    public static readonly RecordId PartyTab = Image(0x00D9, "Party tab's parchment");

    /// <summary>The System tab's plain parchment (<c>BORG8_PauseBGOptions</c>), with nothing painted in.</summary>
    public static readonly RecordId SystemTab = Image(0x00D8, "System tab's parchment");

    /// <summary>
    /// The World tab's parchment, with the world map, the compass and the calendar's days painted in. The three tabs'
    /// images are one scroll: their torn edges run on from one to the next.
    /// </summary>
    public static readonly RecordId WorldTab = Image(0x00DA, "World tab's parchment, with the map and the calendar");

    /// <summary>
    /// The World tab's widgets: today's square on the calendar (drawn 17 square), Camp (<c>BORG8_TitleCamp</c>) and
    /// Journal; and the journal's book and its arrows, up and down.
    /// </summary>
    public static readonly RecordId Today = Image(0x00DC, "today's square on the calendar"), CampTitle = Image(0x00DD, "Camp, on the World tab"), JournalTitle = Image(0x00E6, "Journal, on the World tab"),
        Book = Image(0x0182, "journal's book"), BookUp = Image(0x00D6, "journal's arrow up"), BookDown = Image(0x00D5, "journal's arrow down");

    /// <summary>
    /// The System tab's titles: its list's "Menu" (<c>BORG8_TitleMenui</c>), Options, Load Game, Save Game, the
    /// name entry's (<c>BORG8_TitleEnterName</c>) and the Theatre's "Theater" (<c>Theatre.Build</c>).
    /// </summary>
    public static readonly RecordId MenuTitle = Image(0x00F2, "Menu, the System tab's title"), OptionsTitle = Image(0x00FD, "Options, a System tab title"), LoadTitle = Image(0x00F1, "Load Game, a System tab title"),
        SaveTitle = Image(0x00FF, "Save Game, a System tab title"), EnterNameTitle = Image(0x00F9, "Enter Name, a System tab title"), TheatreTitle = Image(0x0100, "Theater, a System tab title");

    /// <summary>The options' volume bar, a braided rope 152 × 18, and the name entry's key cursor, 15 square.</summary>
    public static readonly RecordId VolumeBar = Image(0x00D7, "volume bar, in the options"), KeyCursor = Image(0x00F8, "cursor over the letters, as a name is entered");

    /// <summary>The parchment C-down's details, barter and training draw on (<c>BORG8_BarterBG</c>), and its shadow.</summary>
    public static readonly RecordId Parchment = Image(0x00E2, "parchment of the details, shops and training"), ParchmentShadow = Image(0x00E4, "shadow of the details' parchment");

    /// <summary>The hit points bar, cut to the share of hit points left (<c>BORG8_HealthBar</c>).</summary>
    public static readonly RecordId HealthBar = Image(0x00E0, "hit points bar, on the Party tab");

    /// <summary>The lists' titles (<c>BORG8_TitleInventory</c> and so on).</summary>
    public static readonly RecordId InventoryTitle = Image(0x00E9, "Inventory, a list's title"), SkillsTitle = Image(0x00EC, "Skills, a list's title"), SpellsTitle = Image(0x00ED, "Spells, a list's title"),
        StatsTitle = Image(0x00EE, "Stats, a list's title");

    /// <summary>The barter window's titles: the loot's, a shop's stock and the party's list beside a shop (<c>BORG8_TitleTreasure</c>, <c>Buy</c>, <c>Sell</c>).</summary>
    public static readonly RecordId TreasureTitle = Image(0x00F0, "Treasure, the title of what's found"), BuyTitle = Image(0x00E7, "Buy, a shop's title"), SellTitle = Image(0x00EB, "Sell, a shop's title");

    /// <summary>The trainer's list's title (<c>BORG8_TitleTrain</c>).</summary>
    public static readonly RecordId TrainTitle = Image(0x00EF, "Train, a trainer's title");

    /// <summary>The arrows beside a list's title that show it has rows above or below (<c>BORG8_ScrollBarArrowUp</c>, <c>Down</c>).</summary>
    public static readonly RecordId ScrollUp = Image(0x38D0, "scroll-up arrow"), ScrollDown = Image(0x38CF, "scroll-down arrow");

    /// <summary>The portrait border (<c>BORG8_PortraitHighlight</c>), and the portrait drawn for one who has none.</summary>
    public static readonly RecordId PortraitBorder = Image(0x00DF, "border of a portrait"), NoPortrait = Image(0x0125, "portrait of anyone who has none");

    /// <summary>
    /// The red arrows that say there's more either way: under the Party tab's knotwork, both ways in trek and left
    /// only in combat; under the System tab's list, right only; and over a save's name (<c>BORG8_SliderArrowLR</c>,
    /// <c>L</c>, <c>R</c>).
    /// </summary>
    public static readonly RecordId SliderBoth = Image(0x3756, "arrow left and right, for more either way"), SliderLeft = Image(0x3755, "arrow left, for more that way"),
        SliderRight = Image(0x3757, "arrow right, for more that way");

    /// <summary>
    /// Each equipment slot's image of what it takes, in the order of the core's <c>EquipmentSlot</c>, which shows while
    /// the slot is empty (<c>gItemSlotBorg8Indecies</c>).
    /// </summary>
    public static readonly IReadOnlyList<RecordId> EmptySlots =
    [
        Image(0x3601, "weapon's empty slot"), Image(0x35F8, "gloves' empty slot"), Image(0x35FA, "first ring's empty slot"), Image(0x35F9, "helmet's empty slot"), Image(0x35F3, "amulet's empty slot"),
        Image(0x35F7, "cloak's empty slot"), Image(0x35F4, "armor's empty slot"), Image(0x35F5, "belt's empty slot"), Image(0x35F6, "boots' empty slot"), Image(0x35FF, "shield's empty slot"),
        Image(0x3600, "wand's empty slot"), Image(0x35FB, "second ring's empty slot"), Image(0x35FC, "first scroll's empty slot"), Image(0x35FD, "second scroll's empty slot"), Image(0x35FE, "third scroll's empty slot"),
    ];

    // ---- As the party walks ----------------------------------------------------------------------------------------------

    /// <summary>The compass's letters, images rather than text. The decomp's names for them are wrong.</summary>
    public static readonly RecordId CompassNorth = Image(0x0018, "N, on the compass"), CompassSouth = Image(0x0019, "S, on the compass"), CompassWest = Image(0x001A, "W, on the compass"),
        CompassEast = Image(0x0017, "E, on the compass");

    /// <summary>
    /// The sundial's ring (also the compass's and the battle's radar's), its rays, the moon by phase (new, crescent and quarter in the first and second
    /// halves of the moon's four weeks, full), and the sun's glow and dot.
    /// </summary>
    public static readonly RecordId SundialRing = Image(0x001B, "ring of the sundial, the compass and the battle's radar"), SundialRays = Image(0x01BA, "rays of the sundial"),
        NewMoon = Image(0x01B8, "new moon, on the sundial"), CrescentEarly = Image(0x01B3, "waxing crescent moon, on the sundial"), CrescentLate = Image(0x01B4, "waning crescent moon, on the sundial"),
        QuarterEarly = Image(0x01B6, "waxing half moon, on the sundial"), QuarterLate = Image(0x01B7, "waning half moon, on the sundial"), FullMoon = Image(0x01B5, "full moon, on the sundial"),
        SunGlow = Image(0x01BB, "sun by day, on the sundial"), SunDot = Image(0x01B9, "sun by night, on the sundial");

    /// <summary>The minimap's dark box, stretched around the plan (<c>WhiteBorderGraySquare</c>), and the dark vignette over it (<c>WhiteBorderAlphaSquare</c>).</summary>
    public static readonly RecordId MinimapBox = Image(0x00F5, "minimap's box"), MinimapVignette = Image(0x00F3, "minimap's dark edges");

    // ---- In battle -------------------------------------------------------------------------------------------------------

    /// <summary>A portrait's large frame (28 × 26) and small one (14 × 13), opaque: a white ring, a black one and grey within.</summary>
    public static readonly RecordId LargeFrame = Image(0x01C6, "large frame of a portrait, in battle"), SmallFrame = Image(0x01C7, "small frame of a portrait, in battle");

    /// <summary>The skull over the dead and fled (40 square, sized to the portrait).</summary>
    public static readonly RecordId Skull = Image(0x016D, "skull over the fallen, in battle");

    /// <summary>A potion's icon (a flask) in the battle's menu.</summary>
    public static readonly RecordId Potion = Image(0x35E5, "potion, in the battle's menu");

    // ---- Popups ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The pieces of the original's feathered popups (<c>WidgetChoiceDia::SetImages</c>), as the machine code loads them: the band, a 1 × 1 white texel of alpha 136, then the gradient above, below, left
    /// and right, and the corners from the top left clockwise. The decomp names three of the gradients wrongly.
    /// </summary>
    public static readonly RecordId PopupBand = Image(0x01C4, "middle of a popup's box");

    /// <inheritdoc cref="PopupBand"/>
    public static readonly IReadOnlyList<RecordId> PopupEdges = [Image(0x01C3, "top edge of a popup's box"), Image(0x01C2, "bottom edge of a popup's box"), Image(0x01C0, "left edge of a popup's box"), Image(0x01C1, "right edge of a popup's box")];

    /// <inheritdoc cref="PopupBand"/>
    public static readonly IReadOnlyList<RecordId> PopupCorners =
        [Image(0x01BC, "top left corner of a popup's box"), Image(0x01BD, "top right corner of a popup's box"), Image(0x01BE, "bottom right corner of a popup's box"), Image(0x01BF, "bottom left corner of a popup's box")];

    // ---- The title screen ------------------------------------------------------------------------------------------------

    /// <summary>The logo's shadow, the logo and PRESS START (<c>IntroMenu.ShowPressStart</c>).</summary>
    public static readonly RecordId LogoShadow = Image(0x0104, "logo's shadow, on the title screen"), Logo = Image(0x0103, "logo, on the title screen"), PressStart = Image(0x0102, "Press Start, on the title screen");

    /// <summary>An image the code names, by its Borg8, and what it is, in a few words that start with what tells it from the rest.</summary>
    private static RecordId Image(int borg8, string says)
    {
        var id = RecordId.Hex(RecordTypes.Image, borg8);
        Said.Add(id, says);
        return id;
    }
}
