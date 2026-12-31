using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <content>The World tab's, the journal's, and those of books, signs' pictures and help.</content>
public static partial class MenuModels
{
    /// <summary>What the World tab's menu shows, besides the moon, which is the trek HUD's.</summary>
    public const string WorldOpen = "open", WorldSettled = "settled", Season = "season", Day = "day", DayRow = "day.row", DayColumn = "day.column", DaySquare = "day.square", Here = "here", HereX = "here.x", HereY = "here.y",
        HerePicture = "here.picture", MapPieces = "pieces", MapTowns = "towns", MapPicture = "picture", MapX = "x", MapY = "y", WorldPlaces = "places", PlaceWhat = "what", PlaceText = "text", PlaceNumber = "number";

    /// <summary>The names of <see cref="PlaceWhat"/>.</summary>
    public const string Camp = "Camp", ToJournal = "Journal";

    /// <summary>What a tab can ask for besides: the tab at either side of it.</summary>
    public const string TabBefore = "tab.previous", TabAfter = "tab.next";

    /// <summary>What the journal's menu shows.</summary>
    public const string Entries = "entries", EntryText = "text", EntryNew = "new", EntryNumber = "number", ReadText = "reading.text", ReadNew = "reading.new", ReadNumber = "reading.number", NoEntries = "none", ReadEntry = "read";

    /// <summary>What a book's shows, with <see cref="Choices"/>.</summary>
    public const string PageText = "text", PagePicture = "picture", PageColor = "color", PulseFrom = "pulse.from", PulseTo = "pulse.to", PageShadow = "shadow", PageShadowX = "shadow.x", PageShadowY = "shadow.y", PageNarrow = "narrow",
        PageHelp = "help";

    private static IReadOnlyList<MenuModel> OfWorld =>
    [
        new(MenuKind.World, "the World tab",
        [
            new(WorldOpen, MenuValueKind.Flag, "Whether the tab is the one that's open, or being gone to. While it isn't, some of it may still be in sight at the side, and none of its choices is the one chosen."),
            new(WorldSettled, MenuValueKind.Flag, "Whether the tabs have come to a stop at this one. It stays so until they've stopped at another, for something to come in once the player is here."),
            new(TabPosition, MenuValueKind.Measure, "How far the tabs are from this one: 0 is here, and 1 at the Party tab.", IsMoving: true),
            new(Season, MenuValueKind.Text, "The half of the season it is: LATE EARTH SEASON."),
            new(Day, MenuValueKind.Number, "The day of that half, from 1 to 28."),
            new(DayRow, MenuValueKind.Number, "Which row of the calendar the day is in, from 0 to 4."),
            new(DayColumn, MenuValueKind.Number, "Which column it's in, from 0 to 6. The calendar's first day is in column 3."),
            new(DaySquare, MenuValueKind.Number, "Which square that is, counted along the rows from 0 to 34, for a picture whose squares aren't quite even."),
            new(MoonPhase, MenuValueKind.Number, "The moon's phase: 0 is new, 1 a crescent, 2 a quarter and 3 full."),
            new(MoonWaxing, MenuValueKind.Flag, "Whether a crescent or a quarter is on its way to full."),
            new(MoonPicture, MenuValueKind.Image, "The game's picture of the moon as it is."),
            new(Here, MenuValueKind.Flag, "Whether the party is somewhere that's on the map: under the open sky in its country."),
            new(HereX, MenuValueKind.Number, "Where the left of the picture that marks them goes, as a piece's x."),
            new(HereY, MenuValueKind.Number, "Where its top goes."),
            new(HerePicture, MenuValueKind.Image, "The picture that marks them, a ring, as the map's record has it."),
        ],
        [
            new(MapPieces, "The pieces of the map that the party has found, in the order they're drawn. Each is placed on a picture 320 by 240, which the World tab's page is.", HasCursor: false,
            [
                new(MapPicture, MenuValueKind.Image, "Its picture."),
                new(MapX, MenuValueKind.Number, "How far across that its left is."),
                new(MapY, MenuValueKind.Number, "How far down it its top is."),
            ]),
            new(MapTowns, "The names of the towns with their dots, found or not, placed as the pieces are.", HasCursor: false,
            [
                new(MapPicture, MenuValueKind.Image, "Its picture."),
                new(MapX, MenuValueKind.Number, "How far across that its left is."),
                new(MapY, MenuValueKind.Number, "How far down it its top is."),
            ]),
            new(WorldPlaces, "What there is to choose: Camp, and then the Journal.", HasCursor: true,
            [
                new(PlaceWhat, MenuValueKind.Choice, "Which it is: Camp or Journal.", Names: [Camp, ToJournal]),
                new(PlaceText, MenuValueKind.Text, "What it's called."),
                new(PlaceNumber, MenuValueKind.Number, "Which it is, from 1."),
            ]),
        ], Commands:
        [
            new(Accept, "Has the party camp, where they can, or opens the journal, whichever the cursor is on."),
            new(Back, "Closes the pause menu."),
            new(TabBefore, "Goes to the tab before, the Party tab."),
            new(TabAfter, "Goes to the tab after, where there is one."),
        ]),
        new(MenuKind.Journal, "the journal",
        [
            new(ReadText, MenuValueKind.Text, "The entry that the cursor is on, for a page that shows one at a time. Empty with none."),
            new(ReadNew, MenuValueKind.Flag, "Whether it's the newest."),
            new(ReadNumber, MenuValueKind.Number, "Which it is, from 1, or 0 with none."),
            new(NoEntries, MenuValueKind.Text, "What's said while there are none, and otherwise nothing."),
        ],
        [
            new(Entries, "The journal's entries, in the order they came. The cursor starts on the newest, or the last.", HasCursor: true,
            [
                new(EntryText, MenuValueKind.Text, "What it says."),
                new(EntryNew, MenuValueKind.Flag, "Whether it's the newest, which hasn't been read before."),
                new(EntryNumber, MenuValueKind.Number, "Which it is, from 1."),
            ]),
        ], Commands:
        [
            new(Accept, "Closes the journal."),
            new(Back, "Closes the journal."),
            new(ReadEntry, "Puts the cursor on the entry that was pressed, and leaves the journal open.", MenuCommandTakes.Row, Entries),
        ]),
        new(MenuKind.Backdrop, "a book",
        [
            new(PageText, MenuValueKind.Text, "What the page says."),
            new(PagePicture, MenuValueKind.Image, "The picture under it, by its backdrop's record."),
            new(PageColor, MenuValueKind.Color, "The colour of the text."),
            new(PulseFrom, MenuValueKind.Color, "The colour that the cursor's choice pulses from."),
            new(PulseTo, MenuValueKind.Color, "The colour it pulses toward."),
            new(PageShadow, MenuValueKind.Color, "The colour of the shadow under the text, or none for no shadow."),
            new(PageShadowX, MenuValueKind.Number, "How far right of the text that is, or 0."),
            new(PageShadowY, MenuValueKind.Number, "How far below it, or 0."),
            new(PageNarrow, MenuValueKind.Flag, "Whether the picture leaves the text less room at its right."),
            new(PageHelp, MenuValueKind.Flag, "Whether it's the help menu, where B goes back a page."),
        ],
        [
            new(Choices, "What can be chosen on the page, or none, where A goes on.", HasCursor: true,
            [
                new(ChoiceText, MenuValueKind.Text, "What the choice says."),
                new(ChoiceNumber, MenuValueKind.Number, "Which it is, from 1."),
            ]),
        ], Commands:
        [
            new(Accept, "Takes the choice that the cursor is on, or with none goes on."),
            new(Back, "In the help menu, goes back a page or closes it. Elsewhere it does nothing."),
        ]),
    ];
}
