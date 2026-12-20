namespace HBHT.Editor;

/// <summary>Which way a key goes over a grid.</summary>
public enum GridStep
{
    Left, Right, Up, Down, PageUp, PageDown, First, Last,
}

/// <summary>How a grid of cells is laid out: as many to a row as fit, from left to right, what's over shared out between them.</summary>
/// <param name="Width">The grid's width, and <paramref name="Height"/> how much of it is in sight.</param>
/// <param name="CellWidth">The least a cell is wide, and <paramref name="CellHeight"/> how tall one is.</param>
public readonly record struct GridShape(int Count, float Width, float Height, float CellWidth, float CellHeight)
{
    public int Columns => Math.Max(1, (int)(Width / CellWidth));

    public int Rows => (Count + Columns - 1) / Columns;

    /// <summary>How tall all of it is.</summary>
    public float Total => Rows * CellHeight;

    /// <summary>The furthest it scrolls.</summary>
    public float MostScroll => Math.Max(0, Total - Height);

    /// <summary>Where a cell is, from the top of all of it.</summary>
    public (float X, float Y, float Width) At(int index)
    {
        var width = Math.Max(Width / Columns, 1);
        return (index % Columns * width, index / Columns * CellHeight, width);
    }

    /// <summary>The cell at a point, counted from the top of all of it, or -1 for none.</summary>
    public int Over(float x, float y)
    {
        if (x < 0 || y < 0 || x >= Width)
            return -1;
        var index = (int)(y / CellHeight) * Columns + Math.Min(Columns - 1, (int)(x / Math.Max(Width / Columns, 1)));
        return index < Count ? index : -1;
    }

    /// <summary>The cells any of which is in sight, scrolled so far.</summary>
    public (int First, int Count) InSight(float scroll)
    {
        var first = Math.Max(0, (int)(scroll / CellHeight)) * Columns;
        var end = Math.Min(Count, (int)MathF.Ceiling((scroll + Height) / CellHeight) * Columns);
        return (Math.Min(first, Count), Math.Max(0, end - first));
    }

    /// <summary>How far to scroll to have a cell in sight: as little as does it, or for one a way off, so that it's in the middle.</summary>
    public float Showing(int index, float scroll)
    {
        var y = At(index).Y;
        if (y + CellHeight < scroll - CellHeight || y > scroll + Height + CellHeight)
            return Math.Clamp(y - (Height - CellHeight) / 2, 0, MostScroll);
        return Math.Clamp(y < scroll ? y : Math.Max(scroll, y + CellHeight - Height), 0, MostScroll);
    }

    /// <summary>Where a key goes from a cell, or from nowhere (-1), which is to the first.</summary>
    public int Go(int from, GridStep step)
    {
        if (Count == 0)
            return -1;
        if (step == GridStep.Last)
            return Count - 1;
        if (from < 0 || step == GridStep.First)
            return 0;
        var page = Math.Max(1, (int)(Height / CellHeight));
        var down = step switch { GridStep.Up => -1, GridStep.Down => 1, GridStep.PageUp => -page, GridStep.PageDown => page, _ => 0 };
        if (down == 0)
            return Math.Clamp(from + (step == GridStep.Left ? -1 : 1), 0, Count - 1);
        // In its own column, as far as there are rows. The last row may have none under it, and then its last is.
        var row = Math.Clamp(from / Columns + down, 0, Rows - 1);
        return Math.Min(row * Columns + from % Columns, Count - 1);
    }
}
