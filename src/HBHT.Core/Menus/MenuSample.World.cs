using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <content>The World tab's, the journal's, and those of books, signs that are pictures and help.</content>
public static partial class MenuSituations
{
    private static IReadOnlyList<MenuSituation> World =>
    [
        new("found", "The whole map found, on the 13th", p => Mapped(p, day: 13)),
        new("some-found", "Some of the map found", p => Mapped(p, day: 5, found: 7)),
        new("none-found", "None of it found, on the first day", p => Mapped(p, day: 1, found: 0)),
        new("last-day", "On the last day", p => Mapped(p, day: 28)),
        new("indoors", "Indoors, with no ring", p => Mapped(p, day: 13, isHere: false)),
        new("beside", "At the side of the Party tab", p => Mapped(p, day: 13, away: 1)),
        new("arriving", "Coming to it from the Party tab", p => Mapped(p, day: 13, play: new MenuPlay(180, 60, Turns: [(0, MenuModels.WorldSettled, false), (SlideTicks, MenuModels.WorldSettled, true)]))),
    ];

    /// <param name="found">How many of the map's pieces have been.</param>
    /// <param name="away">How far off the tabs are.</param>
    private static MenuSample Mapped(PluginSet plugins, int day, int found = int.MaxValue, bool isHere = true, float away = 0, MenuPlay? play = null)
    {
        var map = plugins.TrySingleton<WorldMapRecord>();
        var square = day + 2;
        var isOpen = away < 1;
        return new MenuSample(MenuKind.World, new Dictionary<string, object?>
        {
            [MenuModels.WorldOpen] = isOpen,
            [MenuModels.WorldSettled] = isOpen,
            [MenuModels.Season] = plugins.TrySingleton<CalendarRecord>()?.Seasons is [var season, ..] ? season.First : "",
            [MenuModels.Day] = day,
            [MenuModels.DayRow] = square / 7,
            [MenuModels.DayColumn] = square % 7,
            [MenuModels.DaySquare] = square,
            [MenuModels.MoonPhase] = MenuModels.MoonPhaseOf(2),
            [MenuModels.MoonWaxing] = true,
            [MenuModels.MoonPicture] = TrekHudModel.PictureOf((2, true)),
            [MenuModels.Here] = isHere,
            [MenuModels.HereX] = isHere ? 108 : 0,
            [MenuModels.HereY] = isHere ? 42 : 0,
            [MenuModels.HerePicture] = map?.Marker,
        }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>
        {
            [MenuModels.MapPieces] = [.. (map?.Pieces ?? []).Take(found).Select(p => On(p.Image, p.X, p.Y))],
            [MenuModels.MapTowns] = [.. (map?.Towns ?? []).Select(t => On(t.Image, t.X, t.Y))],
            [MenuModels.WorldPlaces] = [.. new[] { MenuModels.Camp, MenuModels.ToJournal }.Select((n, i) => new Dictionary<string, object?> { [MenuModels.PlaceWhat] = n, [MenuModels.PlaceText] = n, [MenuModels.PlaceNumber] = i + 1 })],
        }, (_, ticks) => 0.6f * (play is null ? away : Math.Clamp(1 - (float)ticks / SlideTicks, 0, 1)), play: play) { HasNoCursor = !isOpen };

        static Dictionary<string, object?> On(RecordId image, int x, int y) => new() { [MenuModels.MapPicture] = image, [MenuModels.MapX] = x, [MenuModels.MapY] = y };
    }

    private static readonly string[] Noted =
    [
        "Maren says that the ferry stopped running the week the lights were seen on the water. No one will say who saw them.",
        "We've crossed the lake.",
        "The mill has been empty for years, but there's fresh flour on the stones, and someone has mended the sluice. We'll go back after dark and see who comes.",
        "It was the miller's brother, whom everyone thought drowned. He asks us to tell no one until the spring, and to take his lantern to the well.",
        "The rope at the well is new.",
    ];

    private static IReadOnlyList<MenuSituation> Journal =>
    [
        new("some-entries", "A few entries, the last of them new", _ => Entered(4, hasNew: true)),
        new("many-entries", "More than there's room for", _ => Entered(24, hasNew: true)),
        new("none-new", "More than there's room for, and none of them new", _ => Entered(24)),
        new("one-entry", "Only one", _ => Entered(1, hasNew: true)),
        new("no-entries", "None yet", _ => Entered(0)),
    ];

    private static MenuSample Entered(int count, bool hasNew = false)
    {
        // It's opened on the last.
        IReadOnlyList<(string Text, bool IsNew)> entries = [.. Enumerable.Range(0, count).Select(i => (Noted[i % Noted.Length], hasNew && i == count - 1))];
        return new MenuSample(MenuKind.Journal, new Dictionary<string, object?>(), new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>
        {
            [MenuModels.Entries] = [.. entries.Select((e, i) => new Dictionary<string, object?> { [MenuModels.EntryText] = e.Text, [MenuModels.EntryNew] = e.IsNew, [MenuModels.EntryNumber] = i + 1 })],
        })
        {
            Starts = Math.Max(count - 1, 0),
            ByCursor = (name, row) => name switch
            {
                MenuModels.ReadText => count > 0 ? entries[row].Text : "",
                MenuModels.ReadNew => count > 0 && entries[row].IsNew,
                MenuModels.ReadNumber => count > 0 ? row + 1 : 0,
                _ => count > 0 ? "" : "There's nothing in the journal yet.",
            },
        };
    }

    private static IReadOnlyList<MenuSituation> Backdrop =>
    [
        new("page", "A page", p => Paged(p, 0, LongPage)),
        new("page-choices", "A page with choices", p => Paged(p, 0, "Which of these do you want to read about?", 4)),
        new("many-choices", "More choices than there's room for", p => Paged(p, 0, LongPage, Subjects.Length)),
        new("shadowed", "A picture whose text has a shadow", p => Paged(p, 10, "TO THE FERRY\nRing twice, and wait.", 2)),
        new("narrow", "A picture with less room", p => Paged(p, 4, LongPage)),
        new("help-page", "A page of help", p => Paged(p, 0, "What do you want to know about?", 6, isHelp: true)),
    ];

    private const string LongPage = "Of the lake there is little to tell that is certain. It was not there in my grandfather's day, for he drove sheep along the valley floor to the coast and back, and slept at an inn whose sign I have seen "
        + "with my own eyes, under two fathoms of water, still hanging. The people of the shore keep a lantern lit for it.";

    private static readonly string[] Subjects = ["The lake", "The ferry, and who keeps it", "The bell", "The old mill", "What's told of the well, and of those who have gone down it by night to look for the lantern", "The road over the hills", "The coast", "Nothing more"];

    /// <param name="backdrop">Which of the game's backdrops it's dressed as.</param>
    private static MenuSample Paged(PluginSet plugins, int backdrop, string text, int choices = 0, bool isHelp = false)
    {
        var look = plugins.TryGet<BackdropRecord>(RecordId.Decimal(RecordTypes.Backdrop, backdrop));
        return new MenuSample(MenuKind.Backdrop, new Dictionary<string, object?>
        {
            [MenuModels.PageText] = text,
            [MenuModels.PagePicture] = look?.Picture ?? MenuImages.Book,
            [MenuModels.PageColor] = look?.TextColor ?? new Rgba(103, 70, 60, 255),
            [MenuModels.PulseFrom] = look?.PulseFrom ?? MenuPulse.ScrollFrom,
            [MenuModels.PulseTo] = look?.PulseTo ?? MenuPulse.ScrollTo,
            [MenuModels.PageShadow] = look?.Shadow?.Color,
            [MenuModels.PageShadowX] = look?.Shadow?.X ?? 0,
            [MenuModels.PageShadowY] = look?.Shadow?.Y ?? 0,
            [MenuModels.PageNarrow] = look?.Narrow ?? false,
            [MenuModels.PageHelp] = isHelp,
        }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>
        {
            [MenuModels.Choices] = [.. Subjects.Take(choices).Select((s, i) => new Dictionary<string, object?> { [MenuModels.ChoiceText] = s, [MenuModels.ChoiceNumber] = i + 1 })],
        });
    }
}
