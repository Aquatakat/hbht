using HBHT.Core.Magic;
using HBHT.Core.Characters;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>
/// UI chrome the menus draw with: images the engine's code names, which need no records and which
/// mods replace as assets under the same IDs (see <c>docs/formats/code-tables.md#assets-the-code-names</c>).
/// </summary>
public static class MenuImages
{
    /// <summary>The Party tab's parchment, with the silhouette, frames and labels painted in.</summary>
    public static readonly RecordId PartyTab = Image(0x00D9);

    /// <summary>The System tab's plain parchment (<c>BORG8_PauseBGOptions</c>), with nothing painted in.</summary>
    public static readonly RecordId SystemTab = Image(0x00D8);

    /// <summary>
    /// The World tab's parchment, with the world map, the compass and the calendar's days painted in. The three tabs'
    /// images are one scroll: their torn edges run on from one to the next.
    /// </summary>
    public static readonly RecordId WorldTab = Image(0x00DA);

    /// <summary>
    /// The World tab's widgets: today's square on the calendar (drawn 17 square), Camp (<c>BORG8_TitleCamp</c>) and
    /// Journal; and the journal's book and its arrows, up and down.
    /// </summary>
    public static readonly RecordId Today = Image(0x00DC), CampTitle = Image(0x00DD), JournalTitle = Image(0x00E6),
        Book = Image(0x0182), BookUp = Image(0x00D6), BookDown = Image(0x00D5);

    /// <summary>
    /// The System tab's titles: its list's "Menu" (<c>BORG8_TitleMenui</c>), Options, Load Game, Save Game, the
    /// name entry's (<c>BORG8_TitleEnterName</c>) and the Theatre's "Theater" (<c>Theatre.Build</c>).
    /// </summary>
    public static readonly RecordId MenuTitle = Image(0x00F2), OptionsTitle = Image(0x00FD), LoadTitle = Image(0x00F1),
        SaveTitle = Image(0x00FF), EnterNameTitle = Image(0x00F9), TheatreTitle = Image(0x0100);

    /// <summary>The options' volume bar, a braided rope 152 × 18, and the name entry's key cursor, 15 square.</summary>
    public static readonly RecordId VolumeBar = Image(0x00D7), KeyCursor = Image(0x00F8);

    /// <summary>The parchment C-down's details, barter and training draw on (<c>BORG8_BarterBG</c>), and its shadow.</summary>
    public static readonly RecordId Parchment = Image(0x00E2), ParchmentShadow = Image(0x00E4);

    /// <summary>The hit points bar, cut to the share of hit points left (<c>BORG8_HealthBar</c>).</summary>
    public static readonly RecordId HealthBar = Image(0x00E0);

    /// <summary>The lists' titles (<c>BORG8_TitleInventory</c> and so on).</summary>
    public static readonly RecordId InventoryTitle = Image(0x00E9), SkillsTitle = Image(0x00EC), SpellsTitle = Image(0x00ED),
        StatsTitle = Image(0x00EE);

    /// <summary>The barter window's titles: the loot's, a shop's stock and the party's list beside a shop (<c>BORG8_TitleTreasure</c>, <c>Buy</c>, <c>Sell</c>).</summary>
    public static readonly RecordId TreasureTitle = Image(0x00F0), BuyTitle = Image(0x00E7), SellTitle = Image(0x00EB);

    /// <summary>The trainer's list's title (<c>BORG8_TitleTrain</c>).</summary>
    public static readonly RecordId TrainTitle = Image(0x00EF);

    /// <summary>The arrows beside a list's title that show it has rows above or below (<c>BORG8_ScrollBarArrowUp</c>, <c>Down</c>).</summary>
    public static readonly RecordId ScrollUp = Image(0x38D0), ScrollDown = Image(0x38CF);

    /// <summary>The portrait border (<c>BORG8_PortraitHighlight</c>), and the portrait drawn for one who has none.</summary>
    public static readonly RecordId PortraitBorder = Image(0x00DF), NoPortrait = Image(0x0125);

    /// <summary>
    /// The red arrows that say there's more either way: under the Party tab's knotwork, both ways in trek and left
    /// only in combat; under the System tab's list, right only; and over a save's name (<c>BORG8_SliderArrowLR</c>,
    /// <c>L</c>, <c>R</c>).
    /// </summary>
    public static readonly RecordId SliderBoth = Image(0x3756), SliderLeft = Image(0x3755), SliderRight = Image(0x3757);

    /// <summary>
    /// Each equipment slot's image of what it takes, by <see cref="EquipmentSlot"/>, which shows while
    /// the slot is empty (<c>gItemSlotBorg8Indecies</c>).
    /// </summary>
    public static readonly IReadOnlyList<RecordId> EmptySlots =
        [.. new[] { 0x3601, 0x35F8, 0x35FA, 0x35F9, 0x35F3, 0x35F7, 0x35F4, 0x35F5, 0x35F6, 0x35FF, 0x3600, 0x35FB, 0x35FC, 0x35FD, 0x35FE }
            .Select(Image)];

    /// <summary>An aspect's icon (<c>getAspectIcon</c>). An item or spell of no aspect has none.</summary>
    public static RecordId? AspectIcon(CharacterRules rules, RecordId? aspect) => rules.AspectOf(aspect)?.Icon;

    /// <summary>Each school's icon (<c>getSchoolIcon</c>). Unschooled has none.</summary>
    public static RecordId? SchoolIcon(CharacterRules rules, RecordId school) => rules.Schools.GetValueOrDefault(school)?.Icon;

    /// <summary>The image record of a Borg8 the engine's code names.</summary>
    internal static RecordId Image(int borg8) => RecordId.Hex(RecordTypes.Image, borg8);
}

/// <summary>
/// The silhouette's 15 slots, in the order the original numbers them (<c>DollEquipmentMenu</c>). The
/// decomp reads cloaks for the helmet's slot; the machine code reads helmets.
/// </summary>
public enum EquipmentSlot
{
    Weapon,
    Gloves,
    Ring1,
    Helmet,
    Amulet,
    Cloak,
    Armor,
    Belt,
    Boots,
    Shield,
    Wand,
    Ring2,
    Scroll1,
    Scroll2,
    Scroll3,
}
