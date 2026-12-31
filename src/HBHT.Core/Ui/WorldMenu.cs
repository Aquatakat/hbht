using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>The World tab's two choices, its only cursor.</summary>
public enum WorldChoice
{
    Camp,
    Journal,
}

/// <summary>
/// The pause menu's World tab (<c>WidgetCalendar</c>, <c>calendar_func</c> at <c>0x8004069c</c> in 1.0): which pieces of the world map have been found, where the party is on it, the season and the day, and Camp and
/// Journal. What it looks like is its menu's (<see cref="Menus.WorldModel"/>, docs/systems/menus.md#the-world-tab).
/// </summary>
public sealed class WorldMenu
{
    /// <summary>The note in an empty journal.</summary>
    public const int NoEntries = 496;

    private readonly GameState _game;
    private readonly MenuText _text;
    private readonly bool _canCamp;
    private readonly string _cannotCamp;

    /// <param name="place">The chunk the player is in, or none, as in a cut-scene's stage.</param>
    /// <param name="outdoors">Whether the sky is the outdoor one, which the party's ring needs.</param>
    public WorldMenu(PluginSet plugins, GameState game, RecordId? place, bool outdoors)
    {
        _game = game;
        _text = MenuText.From(plugins);
        Map = plugins.Singleton<WorldMapRecord>();
        var camping = plugins.Singleton<CampingRecord>();
        _cannotCamp = camping.CannotCamp;
        _canCamp = Camping.Allowed(plugins, place);

        var dayOfSeason = game.Clock.DayOfSeason;
        // At most the 28 the calendar is painted with.
        var half = game.Clock.DaysPerHalf;
        SeasonName = game.Clock.SeasonName;
        Moon = game.Clock.Moon;
        // The grid starts on its fourth column.
        var cell = dayOfSeason % half + 3;
        (DayRow, DayColumn, Day) = (cell / 7, cell % 7, dayOfSeason % half + 1);

        Pieces = [.. Map.Pieces.Where(p => game.Flags.IsSet(p.Flag))];
        if (outdoors && place is { } id && plugins.TryGet<ChunkRecord>(id) is { } chunk && chunk.MapSet == Map.MapSet)
        {
            Marker = ((int)Map.Origin.X + (int)((chunk.Row - 1) * Map.Stride.X),
                (int)Map.Origin.Y + (int)((chunk.Column - Map.FirstColumn) * Map.Stride.Y));
        }
    }

    public WorldMapRecord Map { get; }

    /// <summary>The season's name, as THE EARTH SEASON or LATE EARTH SEASON.</summary>
    public string SeasonName { get; }

    /// <summary>The day of the half of the season, from 1, and where that is on the calendar, whose first day is in the fourth column of its first row.</summary>
    public int Day { get; }

    public int DayRow { get; }

    public int DayColumn { get; }

    /// <summary>The moon as it is (<see cref="Calendar.GameClock.Moon"/>).</summary>
    public (int Phase, bool Waxing) Moon { get; }

    /// <summary>The map's pieces whose flags are set, in order.</summary>
    public IReadOnlyList<MapPiece> Pieces { get; }

    /// <summary>Whether the tabs have come to a stop here, until they have at another.</summary>
    public bool Settled { get; private set; }

    /// <summary>How many ticks it has been stepped for, and the one the cursor last moved at.</summary>
    public int Ticks { get; private set; }

    public int MovedFrom { get; private set; }

    /// <summary>The party's ring's top-left, or none away from the Overworld or indoors.</summary>
    public (int X, int Y)? Marker { get; }

    public WorldChoice Cursor { get; private set; }

    /// <summary>The popups over the tab: what's said, such as that the party can't camp here.</summary>
    public MenuOverlay Overlay { get; } = new();

    /// <summary>What's said, such as that the party can't camp here; A, B or Start closes it.</summary>
    public MenuMessage? Message => Overlay.Message;

    public JournalMenu? Journal { get; private set; }

    /// <summary>Up or down: Camp or Journal. Left and right do nothing.</summary>
    public void MoveCursor(int by)
    {
        if (Message is not null || Journal is not null)
            return;
        var to = by < 0 ? WorldChoice.Camp : WorldChoice.Journal;
        if (to != Cursor)
            (Cursor, MovedFrom) = (to, Ticks);
    }

    /// <summary>
    /// The pointer on Camp or Journal, as <see cref="WorldChoice"/>'s number (<see cref="Pointed.Row"/>). Whether what it was on is there. While the journal is up only a tape from when the pointer could be on one of its
    /// entries says so, and it does nothing.
    /// </summary>
    public bool Point(Pointed on, int at)
    {
        if (on != Pointed.Row || Message is not null)
            return false;
        MoveCursor(at == (int)WorldChoice.Camp ? -1 : 1);
        return true;
    }

    /// <summary>
    /// A (<c>campMenuController</c>): Camp camps where the terrain allows it, and otherwise says it can't; Journal opens
    /// the journal, showing the newest entry once. Returns <see cref="PauseExit.Camp"/> where the party can camp, as the menu
    /// closes and it camps, and otherwise null.
    /// </summary>
    public PauseExit? Accept()
    {
        if (Overlay.CloseMessage())
            return null;
        if (Journal is not null)
        {
            Journal.Close();
            return null;
        }
        if (Cursor == WorldChoice.Camp)
        {
            if (_canCamp)
                return PauseExit.Camp;
            Overlay.Say(_cannotCamp);
            return null;
        }
        Journal = OpenJournal();
        return null;
    }

    /// <summary>B or Start: closes the message or the journal, and otherwise says the menu should close.</summary>
    public bool Back()
    {
        if (Overlay.CloseMessage())
            return true;
        if (Journal is not null)
        {
            Journal.Close();
            return true;
        }
        return false;
    }

    private JournalMenu OpenJournal()
    {
        var flags = _game.Flags;
        var newest = flags.NewestJournalEntry;
        flags.NewestJournalEntry = null;
        var entries = _game.Plugins.All<JournalRecord>(RecordTypes.Journal).ToDictionary(j => j.Id);
        // Journal::Load lists each entry by its own flag (Journal.AddEntry, 0x8005256c), so one whose flag a script or a battle has
        // set is listed though the network hasn't added it yet: after those added, and not in the newest's colour. The flags are
        // plain but entry 32's, derived 5017, whose read brings the network up to date as the list is made and can add to the
        // order, which is why it's taken first.
        var added = flags.JournalOrder.Where(entries.ContainsKey).ToList();
        var waiting = flags.JournalEntries.Where(id => entries.ContainsKey(id) && !added.Contains(id));
        var shown = added.Concat(waiting).Select(id => entries[id]).Where(e => flags.Lists(e.Id));
        return new JournalMenu([.. shown.Select(e => new JournalEntry(e.Text, e.Id == newest))], _text[NoEntries]);
    }

    /// <summary>A 60 Hz tick.</summary>
    /// <param name="showing">Whether the tab is the one showing, or being slid to.</param>
    /// <param name="held">Which way is held on it: 1 for down, −1 for up, or 0.</param>
    public void Step(bool showing, bool sliding, int held = 0)
    {
        Ticks++;
        Overlay.Step();
        if (Journal is { } journal)
        {
            journal.Step(held);
            if (journal.Closed)
                Journal = null;
        }
        if (!sliding)
            Settled = showing;
    }
}
