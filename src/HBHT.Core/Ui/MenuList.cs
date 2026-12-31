namespace HBHT.Core.Ui;

/// <summary>
/// Rows with a cursor that wraps from the last to the first and back (<c>WidgetFastScrollMenu</c>). How many of them are in sight, and how far they've scrolled, is their menu's
/// (docs/systems/menus.md#a-list-that-scrolls).
/// </summary>
/// <param name="rows">The rows.</param>
public sealed class MenuList<TRow>(IReadOnlyList<TRow> rows)
{
    public IReadOnlyList<TRow> Rows
    {
        get;
        set
        {
            field = value;
            Cursor = Math.Clamp(Cursor, 0, Math.Max(0, value.Count - 1));
        }
    } = rows;

    /// <summary>The row the cursor is on. 0 in an empty list.</summary>
    public int Cursor { get; private set; }

    public TRow? Current => Rows.Count == 0 ? default : Rows[Cursor];

    /// <summary>Moves the cursor by a row, wrapping round.</summary>
    public void Move(int by) => Cursor = From(by);

    /// <summary>The row so many from the cursor's, wrapping round: where <see cref="Move"/> would put it. 0 in an empty list.</summary>
    public int From(int by) => Rows.Count == 0 ? 0 : ((Cursor + by) % Rows.Count + Rows.Count) % Rows.Count;

    /// <summary>Puts the cursor on a row, as hovering does.</summary>
    public void Point(int row) => Cursor = Math.Clamp(row, 0, Math.Max(0, Rows.Count - 1));

    /// <summary>
    /// Replaces the rows, keeping the cursor as a member change does: past the end, it goes to the last row, or with <paramref name="resetPastEnd"/>, back to the top.
    /// </summary>
    public void Replace(IReadOnlyList<TRow> rows, bool resetPastEnd)
    {
        if (resetPastEnd && Cursor >= rows.Count)
            Cursor = 0;
        Rows = rows;
    }
}
