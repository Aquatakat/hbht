using System.Numerics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Engine;

/// <summary>The World tab, the journal, and the page of books, signs that are pictures and help, as menus (docs/systems/menus.md#the-world-tab), with the looks they're in.</summary>
public static class WorldMenus
{
    public static readonly RecordId World = RecordId.Named(RecordTypes.Menu, "world"), Journal = RecordId.Named(RecordTypes.Menu, "journal"), Backdrop = RecordId.Named(RecordTypes.Menu, "backdrop");

    private static readonly RecordId Text = Look("world_text"), Piece = Look("world_piece"), Ring = Look("world_ring"), Place = Look("world_place"), PlaceChosen = Look("world_place_chosen"),
        Entry = Look("journal_entry"), EntryNew = Look("journal_entry_new"), Arrow = Look("journal_arrow"),
        Shade = Look("backdrop_darkness"), Picture = Look("backdrop_picture"), Page = Look("backdrop_text"), PageChosen = Look("backdrop_choice");

    private static RecordId Look(string name) => RecordId.Named(RecordTypes.MenuLook, name);

    /// <summary>The menus, for the importer to write.</summary>
    public static IReadOnlyList<MenuRecord> All => [WorldMenu, JournalMenu, BackdropMenu];

    /// <summary>The pause menu's red, and a book's brown.</summary>
    private static Rgba Red => new(130, 80, 80, 255);

    private static Rgba Brown => new(103, 70, 60, 255);

    /// <summary>
    /// Their looks. The ring goes from black toward (165, 158, 255) and back in 20 ticks by whole tenths, and the cursor's title as the pause menu's rows do, by whole twentieths, but in 40, as it turns at the 20th step (<c>WorldMenu.TabStep</c>,
    /// <c>0x80040dc4</c>). A book's colours are its backdrop's own, in place of those here, which are the journal's book's.
    /// </summary>
    public static IReadOnlyList<MenuLookRecord> Looks { get; } =
    [
        new(Text, "The season, on the World tab", Color: Red),
        new(Piece, "The pieces of the World tab's map", Picture: new PictureStyle(Tint: Red)),
        new(Ring, "The ring round the party on the World tab's map", Picture: new PictureStyle(Tint: new Rgba(0, 0, 0, 255), Pulse: new ColorPulse(new Rgba(160, 150, 250, 255), 20))),
        new(Place, "Camp and Journal, on the World tab", Picture: new PictureStyle(Tint: Red)),
        new(PlaceChosen, "Whichever of Camp and Journal the cursor is on", Picture: new PictureStyle(Tint: new Rgba(68, 42, 34, 255), Pulse: new ColorPulse(new Rgba(148, 122, 174, 255), 40))),
        new(Entry, "The journal's entries", Color: new Rgba(98, 70, 60, 255)),
        new(EntryNew, "The journal's newest entry, the first time it's read", Color: new Rgba(130, 80, 140, 255)),
        new(Arrow, "The journal's arrows", Picture: new PictureStyle(Tint: Red)),
        new(Shade, "The world, darkened behind a book", Box: new BoxStyle(new Rgba(0, 0, 0, 255))),
        // Over what 1.0's overscan bars hide of its raw edges, which is the port's choice.
        new(Picture, "The picture of a book, a sign or help", Picture: new PictureStyle(Feather: new BoxSides(16, 12, 16, 12), Ramp: BoxStyle.Popup.Ramp)),
        new(Page, "The text of a book, a sign or help, and its choices", Color: Brown),
        new(PageChosen, "The choice that the cursor is on in a book or in help", Color: new Rgba(100, 100, 100, 100), Chosen: new MenuChosen(Pulse: new ColorPulse(new Rgba(255, 255, 255, 255), 38))),
    ];

    /// <summary>
    /// The credits' (<c>Credits.Start</c>, <c>0x8002c22c</c> on) and a cinematic's captions' (<c>TextBand.Create</c>, <c>0x80055800</c>), which the code lays out. The captions' box goes down to the screen's foot, with no feather there.
    /// </summary>
    public static IReadOnlyList<MenuLookRecord> OtherLooks { get; } =
    [
        new(MenuLooks.CreditsHeading, "The credits' headings", Color: new Rgba(225, 225, 0, 255)),
        new(MenuLooks.CreditsName, "The credits' names", Color: new Rgba(225, 225, 225, 255)),
        new(MenuLooks.CreditsEnd, "The End, after the credits", Color: new Rgba(255, 255, 255, 255)),
        new(MenuLooks.Caption, "A cinematic's captions", Color: new Rgba(225, 225, 225, 200), Box: BoxStyle.Popup with { Feather = new BoxSides(16, 11, 16, 0) }),
    ];

    /// <summary>
    /// What <see cref="MenuImages.WorldTabPlain"/> is made by: the World tab's page with what's painted into it covered by plain parchment. The calendar's days and moons are covered from the band above them; then the map, its
    /// grey wash with the coasts and the sea from x 32 to 153 and from torn edge to torn edge, in three columns from the outside in, each a piece at the top and the bottom in two to follow the torn edge, leaving its darkened
    /// rim, and two in the middle; the compass rose's left, outside the wash; and the arrow under the map. The map's pieces come mostly from beside the calendar, the only plain parchment as large, so several sources serve more
    /// than once. Each was picked for the least stain and overlaps its neighbours' little if at all, and nothing painted or torn is in it or a pixel round it.
    /// </summary>
    internal static readonly PlainImage.Patch[] PlainPage =
    [
        new(new(155, 58, 265, 94), 155, 28), new(new(155, 94, 265, 130), 155, 28), new(new(155, 130, 265, 144), 155, 28),
        new(new(133, 30, 154, 64), 270, 150), new(new(112, 29, 133, 64), 4, 52),
        new(new(112, 64, 154, 110), 266, 98), new(new(112, 110, 154, 156), 266, 148),
        new(new(133, 156, 154, 206), 268, 84), new(new(112, 156, 133, 212), 268, 34),
        new(new(154, 195, 181, 205), 262, 164),
        new(new(30, 24, 50, 64), 282, 92), new(new(50, 21, 71, 64), 270, 144),
        new(new(30, 64, 71, 110), 158, 142), new(new(30, 110, 71, 156), 266, 134),
        new(new(30, 156, 50, 211), 276, 56), new(new(50, 156, 71, 211), 212, 150),
        new(new(14, 156, 30, 213), 4, 28),
        new(new(91, 20, 112, 64), 272, 144), new(new(71, 23, 91, 64), 270, 96),
        new(new(71, 64, 112, 110), 266, 34), new(new(71, 110, 112, 156), 226, 156),
        new(new(91, 156, 112, 209), 272, 94), new(new(71, 156, 91, 210), 268, 34),
    ];

    private static MenuValue<MenuSize> Whole => MenuSize.Percent(100);
    private static MenuValue<MenuSize> Px(int pixels) => MenuSize.Pixels(pixels);
    private static MenuValue<RecordId> Of(RecordId image) => new(null, image);
    private static MenuValue<RecordId> From(string bind) => new(bind, null);
    private static Vector2 Middle => new(0.5f, 0.5f);
    private static MenuGate Is(string bind, params string[] those) => new(bind, Is: those.Length == 0 ? null : those);
    private static MenuGate Not(string bind) => new(bind, Inverted: true);
    private static Dictionary<RecordId, MenuInStyle> InAll(string root) => Menus.Styles.ToDictionary(s => s.Id, s => new MenuInStyle(s.Lines, root));

    /// <summary>Today's square is painted 1 or 2 left of its column, by which one it is (a table at <c>0x800d0b50</c>, whose others are 2).</summary>
    private static readonly HashSet<int> OneLeft = [4, 8, 9, 11, 12, 13, 14, 15, 16, 17, 18, 21, 23, 26, 28, 29];

    /// <summary>How long the pieces of the map take to come in: 5 of 255 a tick (<c>0x80049428</c>).</summary>
    private const int PiecesTake = 51;

    /// <summary>
    /// The World tab, in the original's frame, whose picture has the map's sea, the calendar and the arrow to the Party tab painted in. The rest is over it: the map's pieces, the towns, the ring, the season's name, today and the two
    /// titles. Beside another tab it's faded into the same page with nothing painted in.
    /// </summary>
    public static MenuRecord WorldMenu => new(World, MenuKind.World, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["world"] = new(Width: Whole, Height: Whole),
        // Whatever's at either side of the page is the tab there.
        ["beside"] = new("world", At: Middle, Width: Whole, Height: Px(180), Stack: MenuStack.Row),
        ["before"] = new("beside", Width: MenuSize.Fill, Height: Whole, Press: MenuModels.TabBefore),
        ["between"] = new("beside", 1, Width: Px(320)),
        ["after"] = new("beside", 2, Width: MenuSize.Fill, Height: Whole, Press: MenuModels.TabAfter),
        ["page"] = new("world", 1, At: Middle, Width: Px(320), Height: Px(240), Image: Of(MenuImages.WorldTab)),
        // Each row has no room of its own, so that all of them are at the page's corner.
        ["pieces"] = new("page", Width: Whole, Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.MapPieces, "piece"), Opacity: new MenuValue<float>(MenuModels.WorldSettled, null, [new(0, 0), new(1, 1)]), Glide: PiecesTake),
        ["piece_place"] = new("pieces", Width: Px(0), Height: Px(0)),
        ["piece"] = On("piece_place", "piece") with { Look = Piece },
        ["towns"] = new("page", 1, Width: Whole, Stack: MenuStack.Column, Rows: new MenuRows(MenuModels.MapTowns, "town")),
        ["town_place"] = new("towns", Width: Px(0), Height: Px(0)),
        ["town"] = On("town_place", "town"),
        ["here"] = new("page", 2, Width: Whole, Height: Whole, Visible: Is(MenuModels.WorldOpen)),
        ["ring"] = new("here", X: new MenuValue<int>(MenuModels.HereX, null), Y: new MenuValue<int>(MenuModels.HereY, null), Look: Ring, Image: From(MenuModels.HerePicture), Visible: Is(MenuModels.Here)),
        ["season"] = new("page", 3, X: 160, Y: 40, Width: Px(100), Look: Text, Text: $"{{{MenuModels.Season}}}", Wrap: true),
        ["day"] = new("page", 4, X: new MenuValue<int>(MenuModels.DayColumn, null, [new(0, 160), new(6, 160 + 6 * 14)]), Y: new MenuValue<int>(MenuModels.DayRow, null, [new(0, 65), new(4, 65 + 4 * 14)]), Width: Px(17), Height: Px(17)),
        ["today"] = new("day", X: new MenuValue<int>(MenuModels.DaySquare, null, [.. Enumerable.Range(0, 35).Select(i => new MenuStop<int>(i, OneLeft.Contains(i) ? -1 : -2))]), Width: Px(17), Height: Px(17),
            Image: Of(MenuImages.Today)),
        ["places"] = new("page", 5, X: 192, Y: 155, Width: Px(66), Stack: MenuStack.Column, Gap: 2, Rows: new MenuRows(MenuModels.WorldPlaces, "place")),
        ["camp"] = new("places", X: 23, Visible: Is($"place.{MenuModels.PlaceWhat}", MenuModels.Camp)),
        ["camp_title"] = new("camp", Look: Place, Image: Of(MenuImages.CampTitle), Visible: Not($"place.{MenuModels.Chosen}")),
        ["camp_chosen"] = new("camp", 1, Look: PlaceChosen, Image: Of(MenuImages.CampTitle), Visible: Is($"place.{MenuModels.Chosen}")),
        ["journal"] = new("places", 1, Visible: Is($"place.{MenuModels.PlaceWhat}", MenuModels.ToJournal)),
        ["journal_title"] = new("journal", Look: Place, Image: Of(MenuImages.JournalTitle), Visible: Not($"place.{MenuModels.Chosen}")),
        ["journal_chosen"] = new("journal", 1, Look: PlaceChosen, Image: Of(MenuImages.JournalTitle), Visible: Is($"place.{MenuModels.Chosen}")),
        // Round the arrow that's painted at the map's foot, with a little room.
        ["arrow"] = new("page", 6, X: 141, Y: 194, Width: Px(39), Height: Px(14), Press: MenuModels.TabBefore),
        ["veil"] = new("page", 7, Width: Whole, Height: Whole, Image: Of(MenuImages.WorldTabPlain), Opacity: new MenuValue<float>(MenuModels.TabPosition, null, [new(0, 0), new(1, 0.6f)])),
    }, "The World tab", Styles: InAll("world"));

    /// <summary>A picture of the map's in one of its lists' rows, where the map's record has it.</summary>
    private static MenuElement On(string holder, string row) =>
        new(holder, X: new MenuValue<int>($"{row}.{MenuModels.MapX}", null), Y: new MenuValue<int>($"{row}.{MenuModels.MapY}", null), Image: From($"{row}.{MenuModels.MapPicture}"));

    /// <summary>The strips of the book that are drawn again over its text at either end, from the top, by where each is and how solid (<c>0x80052a90</c> on).</summary>
    private static readonly (int Top, int Bottom, float Share)[] Edges = [(28, 33, 0.75f), (33, 35, 0.5f), (35, 37, 0.25f), (37, 40, 0.125f), (210, 213, 0.125f), (213, 215, 0.25f), (215, 217, 0.5f), (217, 220, 0.75f)];

    /// <summary>
    /// The journal (<c>InitMenu</c>, <c>0x80052228</c>): the book, and the entries from (64, 30) to (245, 220), 4 apart, with a blank line and the gap before the first and after the last (<c>boundY0</c>, <c>vSpace</c>). Up and
    /// down bring in the next entry that isn't wholly in sight, 5 pixels a tick (<c>scrollSpeed</c>), and the book's own picture over its ends fades it into the page.
    /// </summary>
    public static MenuRecord JournalMenu
    {
        get
        {
            var elements = new Dictionary<string, MenuElement>
            {
                ["journal"] = new(Width: Whole, Height: Whole, Press: MenuModels.Accept),
                ["book"] = new("journal", At: Middle, Width: Px(320), Height: Px(240), Image: Of(MenuImages.Book)),
                ["entries"] = new("book", X: 64, Y: 30, Width: Px(181), Height: Px(190), Stack: MenuStack.Column, Gap: 4, Rows: new MenuRows(MenuModels.Entries, "entry"),
                    Scroll: new MenuScroll(Keep: MenuKeep.Reading, Pace: 5, Ends: 15)),
                ["entry"] = new("entries", Width: MenuSize.Fill, Look: Entry, Text: $"{{entry.{MenuModels.EntryText}}}", Wrap: true, Visible: Not($"entry.{MenuModels.EntryNew}")),
                ["entry_new"] = new("entries", 1, Width: MenuSize.Fill, Look: EntryNew, Text: $"{{entry.{MenuModels.EntryText}}}", Wrap: true, Visible: Is($"entry.{MenuModels.EntryNew}")),
                ["none"] = new("book", 1, X: 64, Y: 45, Width: Px(181), Look: Entry, Text: $"{{{MenuModels.NoEntries}}}", Wrap: true, Visible: Is(MenuModels.NoEntries)),
                ["above"] = Way(MenuImages.BookUp, 30, MenuModels.Above),
                ["below"] = Way(MenuImages.BookDown, 184, MenuModels.Below),
            };
            foreach (var (i, (top, bottom, share)) in Edges.Index())
            {
                elements[$"edge_{i + 1}"] = new("book", 2, X: 62, Y: top, Width: Px(183), Height: Px(bottom - top), Clip: new MenuClipping(), Opacity: share);
                elements[$"edge_{i + 1}_book"] = new($"edge_{i + 1}", X: -62, Y: -top, Image: Of(MenuImages.Book));
            }
            return new(Journal, MenuKind.Journal, MenuResolution.Lines, elements, "The journal", FadeIn: 4.25f, FadeOut: 4.25f, Styles: InAll("journal"));

            // They come and go at half the book's pace.
            static MenuElement Way(RecordId image, int y, string more) =>
                new("book", 3, X: 247, Y: y, Look: Arrow, Image: Of(image), Opacity: new MenuValue<float>($"{MenuModels.Entries}.{more}", null, [new(0, 0), new(1, 1)]), Glide: 9);
        }
    }

    /// <summary>
    /// The page of a book, a sign or the help menu (<c>Backdrop.Widgets</c>, <c>0x80046db8</c>): the darkened world, the picture that its backdrop's record names, its text from (64, 30), in 192 pixels or, where the picture needs the
    /// room, 176, and its choices from x 75, 4 under it and 4 apart, but never above y 55. The choices scroll in what's left above y 205.
    /// </summary>
    public static MenuRecord BackdropMenu => new(Backdrop, MenuKind.Backdrop, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["backdrop"] = new(Width: Whole, Height: Whole),
        ["darkness"] = new("backdrop", Width: Whole, Height: Whole, Look: Shade, Opacity: 1 - 128 / 255f),
        ["page"] = new("backdrop", 1, At: Middle, Width: Px(320), Height: Px(240), Look: Picture, Image: From(MenuModels.PagePicture)),
        // Cut off with a little room round it for a shadow.
        ["words"] = new("page", X: 60, Y: 26, Width: Px(200), Height: Px(179), Padding: new MenuSides(4, 4, 4), Stack: MenuStack.Column, Gap: 4, Clip: new MenuClipping()),
        ["text"] = new("words", Width: new MenuValue<MenuSize>(MenuModels.PageNarrow, null, [new(0, MenuSize.Pixels(192)), new(1, MenuSize.Pixels(176))]), MinHeight: 21, Look: Page, Text: $"{{{MenuModels.PageText}}}", Wrap: true,
            Ink: Written),
        ["choices"] = new("words", 1, Width: MenuSize.Fill, Height: MenuSize.Fill, Margin: new MenuSides(Left: 11), Stack: MenuStack.Column, Gap: 4, Rows: new MenuRows(MenuModels.Choices, "choice"), Scroll: new MenuScroll(8),
            Ease: MenuEase.Out),
        ["choice"] = new("choices", Width: MenuSize.Fill, Look: Page, Text: $"{{choice.{MenuModels.ChoiceText}}}", Wrap: true, Visible: Not($"choice.{MenuModels.Chosen}"), Ink: Written),
        // The cursor's has no shadow (WidgetScrollMenu.Step, 0x800b0248).
        ["choice_chosen"] = new("choices", 1, Width: MenuSize.Fill, Look: PageChosen, Text: $"{{choice.{MenuModels.ChoiceText}}}", Wrap: true, Visible: Is($"choice.{MenuModels.Chosen}"),
            Ink: new MenuInk(new MenuValue<Rgba>(MenuModels.PulseFrom, null), new MenuValue<Rgba>(MenuModels.PulseTo, null))),
    }, "A book, a sign that's a picture, or help", FadeIn: 4.25f, FadeOut: 4.25f, Styles: InAll("backdrop"));

    private static MenuInk Written => new(new MenuValue<Rgba>(MenuModels.PageColor, null), Shadow: new MenuValue<Rgba>(MenuModels.PageShadow, null), ShadowX: new MenuValue<int>(MenuModels.PageShadowX, null),
        ShadowY: new MenuValue<int>(MenuModels.PageShadowY, null));
}
