using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>A Theatre row: a cinematic, and whether it has been seen, so its title shows and A plays it.</summary>
public sealed record TheatreRow(CinematicRecord Cinematic, bool Seen)
{
    /// <summary>What an unseen cinematic's row shows (<c>Theatre.Dashes</c>, <c>0x800d0ee0</c>).</summary>
    public const string Dashes = "----------------";

    /// <summary>The title, or the dashes.</summary>
    public string Label => Seen ? Cinematic.Name! : Dashes;
}

/// <summary>
/// The System tab's Theater page (<c>theatermenu.cpp</c>; <c>Theatre.Build</c>, <c>0x80044444</c> in 1.0): a row for
/// each cinematic the Theatre lists, its title once its done flag is set and 16 dashes until then. A on a title plays
/// it again (<c>Theatre.Play</c>, <c>0x80044aa4</c>); on the dashes it does nothing. B or Start goes back to the list.
/// </summary>
/// <remarks>
/// The rows are the DB's titles in their order, each listed by its flag (<c>Theatre.AddRows</c>, <c>0x800447e8</c>), which
/// the importer keeps on the cinematics' records, so the rows are the cinematics with a title in their order: the
/// opening, the Shadow's, Roog's and the ending. The cursor starts on the first, and wraps. What it looks like is a menu's that's a record (docs/systems/menus.md#the-theatre).
/// </remarks>
public sealed class TheatreMenu
{
    /// <param name="isSet">Whether a flag is set, for the cinematics' done flags.</param>
    /// <param name="clock">What its menu goes by, which goes on once the page is gone.</param>
    /// <param name="fades">Whether it fades in, rather than being there at once.</param>
    public TheatreMenu(PluginSet plugins, Func<RecordId, bool> isSet, IMenuClock? clock = null, bool fades = true)
    {
        Clock = clock ?? new MenuClock();
        OpenedAt = Clock.Ticks;
        ShownFrom = fades ? OpenedAt : OpenedAt - (int)MenuRecord.Longest;
        Items = new MenuList<TheatreRow>([.. plugins.InOrder(plugins.All<CinematicRecord>(RecordTypes.Cinematic), c => c.Id)
            .Where(c => c.Name is not null)
            .Select(c => new TheatreRow(c, CinematicPlayer.InTheatre(c, isSet)))]);
    }

    public MenuList<TheatreRow> Items { get; }

    /// <summary>What its menu goes by (<see cref="Menus.TheatreModel"/>), the ticks of it that the page opened and was left at, and the one it has been up from as it's drawn.</summary>
    public IMenuClock Clock { get; }
    public int OpenedAt { get; }
    public int ShownFrom { get; }
    public int ClosedFrom { get; private set; }

    /// <summary>Whether it has been left.</summary>
    public bool IsClosed { get; private set; }

    internal void Close() => (IsClosed, ClosedFrom) = (true, Clock.Ticks);

    /// <summary>The cinematic A chose to play, which closes the menu.</summary>
    public CinematicRecord? Chosen { get; private set; }

    public void MoveCursor(int by) => Items.Move(by);

    public void Point(int row) => Items.Point(row);

    public void Accept()
    {
        if (Items.Current is { Seen: true } row)
            Chosen = row.Cinematic;
    }
}
