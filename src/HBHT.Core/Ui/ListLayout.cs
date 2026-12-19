namespace HBHT.Core.Ui;

/// <summary>
/// Where a menu's list sits in the 320 × 240 frame and how far apart its rows are, which the original fixes for each list
/// and ADR 0014 keeps at every screen size: the bounds it draws and takes the mouse in (right and bottom exclusive), and
/// the rows' pitch. The views draw a list and test the mouse against it from one of these, and the core sizes the
/// list's <see cref="MenuList{TRow}.Visible"/> from it, so scrolling needs no view.
/// </summary>
/// <remarks>
/// The list's arrows, which show rows are hidden, are 15 in from each side and 13 above its top (<c>WidgetScrollArrows</c>).
/// </remarks>
public readonly record struct ListLayout(ScreenRect Bounds, int RowHeight)
{
    /// <summary>How far in from the bounds' sides the arrows are, and how far above its top.</summary>
    public const int ArrowInset = 15, ArrowRise = 13;

    /// <summary>How many rows fit: the bounds' height over the pitch, which the original's lists show (8 of 13, the stats' 6 of 11, 6 of 13).</summary>
    public int Visible => (Bounds.Bottom - Bounds.Top) / RowHeight;

    /// <summary>Where the arrow for rows hidden above is drawn.</summary>
    public (int X, int Y) UpArrow => (Bounds.Left + ArrowInset, Bounds.Top - ArrowRise);

    /// <summary>Where the arrow for rows hidden below is drawn.</summary>
    public (int X, int Y) DownArrow => (Bounds.Right - ArrowInset, Bounds.Top - ArrowRise);

    /// <summary>The gap kept between a long name and the number after it, and between that and the list's right edge.</summary>
    public const int NameGap = 4;

    /// <summary>
    /// A row's name and the number after it, kept apart: how far right of its column the number goes, 0 unless the name runs
    /// into it, as every one of the base game's stays clear of it, and the name, cut short where there's no more room
    /// (<see cref="TextLayout.Fit"/>).
    /// </summary>
    /// <param name="nameAt">Where the name starts, from the list's left edge.</param>
    /// <param name="valueAt">Where the number's column is, from the list's left edge.</param>
    /// <param name="valueWidth">How wide the number is, with what follows it.</param>
    public (string Name, int Shift) Row(TextLayout font, string name, int nameAt, int valueAt, int valueWidth)
    {
        var most = Math.Max(0, Bounds.Right - Bounds.Left - NameGap - valueAt - valueWidth);
        var shift = Math.Clamp(nameAt + font.Width(name) + NameGap - valueAt, 0, most);
        return (font.Fit(name, valueAt + shift - NameGap - nameAt), shift);
    }

    /// <summary>The same list moved <paramref name="by"/> across, as it slides in or out.</summary>
    public ListLayout Shifted(int by) => this with { Bounds = new ScreenRect(Bounds.Left + by, Bounds.Top, Bounds.Right + by, Bounds.Bottom) };

    /// <summary>A list of rows, showing as many as fit.</summary>
    public MenuList<TRow> List<TRow>(IReadOnlyList<TRow> rows) => new(rows, Visible);

    /// <summary>
    /// The row of <paramref name="list"/> under a point in the frame, if the point is in the bounds and the list has
    /// a row there.
    /// </summary>
    public int? RowAt<TRow>(MenuList<TRow> list, float x, float y)
    {
        if (x < Bounds.Left || x >= Bounds.Right || y < Bounds.Top || y >= Bounds.Bottom)
            return null;
        var row = list.First + (int)(y - Bounds.Top) / RowHeight;
        return row < list.Rows.Count ? row : null;
    }
}
