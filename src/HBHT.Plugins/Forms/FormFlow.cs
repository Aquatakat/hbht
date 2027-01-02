namespace HBHT.Plugins.Forms;

/// <summary>What a text in a form is, which says how large and how bright it's written.</summary>
public enum FormText
{
    /// <summary>What a field has, and the title of an object or a list.</summary>
    Value,
    /// <summary>A field's name, over it.</summary>
    Name,
    /// <summary>What there is to say of something: what's wrong with it, what's in it where it's folded up, what isn't set.</summary>
    Help,
}

/// <summary>What <see cref="FormFlow"/> asks of whoever draws the form.</summary>
public interface IFormRuler
{
    /// <summary>How wide a text is on one line. The same few are asked for again and again, so they're to be remembered.</summary>
    float WidthOf(string text, FormText kind);

    /// <summary>How tall a text is, broken to a width.</summary>
    float HeightOf(string text, float width, FormText kind);

    /// <summary>What's typed in a field that isn't the record's yet, or null.</summary>
    string? TypedIn(FormField field);

    /// <summary>Where a text is that's being typed in, or null for any other row: it keeps its box and its width until it's left, as another box would have neither the caret nor what's been picked.</summary>
    FormSpot? Held(FormRow row);

    /// <summary>How tall a control of the page's own is at a width (<see cref="FormRowKind.Panel"/>).</summary>
    float PanelHeight(string name, float width);

    /// <summary>Whether what a note says is wrong can be put right with a button under it.</summary>
    bool HasFix(FormRow note);
}

/// <summary>A place in a form, in pixels.</summary>
public readonly record struct FormPlace(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;

    public float Bottom => Y + Height;
}

/// <summary>Where a row goes.</summary>
/// <param name="Place">All of it, in the form.</param>
/// <param name="Body">What the field's changed by, in the row; for a row that has nothing of the kind, all that's right of where it starts.</param>
/// <param name="Line">Which line down the form it's in, which fields side by side share.</param>
/// <param name="IsCell">Whether it's a field with its name over it, among others across, rather than a line of its own.</param>
/// <param name="IsLong">Whether it's a text that has a box of several lines.</param>
/// <param name="Halves">How many half columns wide its body is, or 0 for one that goes by none.</param>
public sealed record FormSpot(FormPlace Place, FormPlace Body, int Line, bool IsCell = false, bool IsLong = false, int Halves = 0);

/// <summary>The columns there are across a width. Each is of two halves, which two numbers share.</summary>
public readonly record struct FormColumns(int Count, float Width)
{
    /// <summary>The narrowest a column is of use, with a link's name in it, the widest, and the space between two.</summary>
    public const int Least = 220, Widest = 320, Gap = 16;

    /// <summary>The most there are, however wide the form is: a line of more is longer than an eye goes along and back.</summary>
    public const int Most = 4;

    /// <summary>The most a form takes of its page across, but for what lays out its own columns.</summary>
    public const int Page = Most * Widest + (Most - 1) * Gap;

    public static FormColumns Across(float width)
    {
        var count = Math.Clamp((int)((width + Gap) / (Least + Gap)), 1, Most);
        return new(count, Math.Clamp((width - (count - 1) * Gap) / count, 40, Widest));
    }

    public float Half => (Width - Gap) / 2;

    /// <summary>How wide some halves are together, with the space between them.</summary>
    public float Of(int halves) => halves * (Half + Gap) - Gap;

    /// <summary>The fewest whole columns something fits in, in halves, up to a number of columns.</summary>
    public int Holding(float width, int most)
    {
        var columns = 1;
        while (columns < Math.Min(most, Count) && Of(columns * 2) < width)
            columns++;
        return columns * 2;
    }
}

/// <summary>
/// Where each row of a form goes at a width (docs/systems/editor.md#how-its-laid-out). A field has its name over it, and fields go across in columns, as many as there's room for, each as wide as what it
/// holds has a use for. What's wrong with one is under it. An object, a list and an element each start a line of their own, with their fields in columns under it.
/// </summary>
public sealed class FormFlow
{
    /// <summary>How tall a line is, a box in it, a field's name over its box, a section's title and a table's.</summary>
    public const int Line = 27, Inner = 25, Name = 18, Section = 36, TableHead = 22;

    /// <summary>The space at a row's left for the bar that says what the mod changes and for the arrow that folds it, how far each level goes in, and what a field beside others has for its bar.</summary>
    public const int Bar = 4, Arrow = 16, Indent = 14, Gutter = 8;

    // Between two lines of fields, and over what starts something else.
    private const int Between = 5, Air = 8, ColumnGap = 22, Right = 6;

    // How far in a page's own control starts what's in it.
    private const int PanelInset = 6;

    private readonly IReadOnlyList<FormRow> _rows;
    private readonly IFormRuler _ruler;
    private readonly FormSpot[] _spots;
    private readonly List<(float X, float Top, float Bottom)> _guides = [];
    private int _line;

    public FormFlow(IReadOnlyList<FormRow> rows, float width, IFormRuler ruler)
    {
        (_rows, _ruler, _spots) = (rows, ruler, new FormSpot[rows.Count]);
        var y = 0f;
        for (var i = 0; i < rows.Count;)
        {
            var from = i;
            if (rows[i].In is null)
            {
                while (i < rows.Count && rows[i].In is null)
                    i++;
                y = Block(from, i, 0, width, y);
                continue;
            }
            var columns = new List<(FormColumn Column, int From, int To)>();
            while (i < rows.Count && rows[i].In is { } column)
            {
                from = i;
                while (i < rows.Count && ReferenceEquals(rows[i].In, column))
                    i++;
                columns.Add((column, from, i));
            }
            y = SideBySide(columns, width, y);
        }
        Height = y;
    }

    public IReadOnlyList<FormSpot> Spots => _spots;

    public float Height { get; }

    /// <summary>The lines down the left of what's in each object or list that's folded out.</summary>
    public IReadOnlyList<(float X, float Top, float Bottom)> Guides => _guides;

    /// <summary>Where what a line has to say starts: past its bar, its levels and its arrow.</summary>
    public static float StartOf(FormRow row) => Bar + row.Depth * Indent + Arrow;

    /// <summary>Whether a row goes among others across, with its name over it. An element of a list doesn't: its place in the list is its name, and a list is read down.</summary>
    public static bool IsCell(FormRow row) => row is { IsElement: false, Table: null, In: not { IsTight: true } }
        && (row.Kind is FormRowKind.Value or FormRowKind.Compact or FormRowKind.Kind || row is { Kind: FormRowKind.Nest, Field.IsSet: false });

    /// <summary>Whether a field's name is beside its box rather than over it, as a tick's is.</summary>
    public static bool IsBeside(FormRow row) => row is { Kind: FormRowKind.Value, Field.Type.Kind: FieldKind.Switch };

    /// <summary>The rows over or under one, the nearest line's first, and in a line the one that's most nearly straight up or down first.</summary>
    /// <param name="from">Where from, or -1 for the top.</param>
    public IEnumerable<int> Along(int from, int direction)
    {
        var (line, x) = from < 0 ? (-1, 0) : (_spots[from].Line, _spots[from].Place.X);
        for (var i = from + direction; i >= 0 && i < _rows.Count;)
        {
            if (_spots[i].Line == line)
            {
                i += direction;
                continue;
            }
            var (next, start) = (_spots[i].Line, i);
            while (i >= 0 && i < _rows.Count && _spots[i].Line == next)
                i += direction;
            foreach (var row in Enumerable.Range(Math.Min(start, i - direction), Math.Abs(i - start)).OrderBy(r => Math.Max(0, Math.Max(_spots[r].Place.X - x, x - _spots[r].Place.Right + 1))))
                yield return row;
        }
    }

    // ---- Down the form ---------------------------------------------------------------------------------------------------

    private float Block(int from, int to, float left, float width, float y)
    {
        for (var i = from; i < to;)
        {
            y += i == from ? 0 : Over(i);
            if (IsCell(_rows[i]))
            {
                y = Across(ref i, to, left, width, y);
                continue;
            }
            var row = _rows[i];
            _spots[i] = Whole(row, left, row.Kind is FormRowKind.Section or FormRowKind.Panel || row.Table is not null ? width : Math.Min(width, FormColumns.Page + StartOf(row) + Right), y);
            y = _spots[i++].Place.Bottom;
        }
        for (var i = from; i < to; i++)
        {
            if (_rows[i] is not { Kind: FormRowKind.Nest, IsOpen: true, Depth: var depth })
                continue;
            var last = i;
            while (last + 1 < to && (_rows[last + 1].Depth > depth || last == i && _rows[last + 1] is { Kind: FormRowKind.Note } note && note.Depth == depth))
                last++;
            _guides.Add((left + Bar + depth * Indent + 5.5f, _spots[i].Place.Bottom, Enumerable.Range(i, last - i + 1).Max(r => _spots[r].Place.Bottom)));
        }
        return y;
    }

    /// <summary>The space over a row: what's in something is set off from what comes after it, and an object or a list from what's before.</summary>
    private int Over(int at)
    {
        var (row, was) = (_rows[at], _rows[at - 1]);
        return row.Kind == FormRowKind.Add ? 2 : was.Kind is FormRowKind.Section or FormRowKind.Heading or FormRowKind.TableHead || row.Kind is FormRowKind.Note or FormRowKind.Section || row.Table is not null ? 0
            : was.Depth > row.Depth ? row.IsElement ? 2 : Air
            : row is { Kind: FormRowKind.Nest, IsElement: false } && was.Depth == row.Depth ? Air
            : 0;
    }

    /// <summary>A row with the width to itself.</summary>
    private FormSpot Whole(FormRow row, float left, float width, float y)
    {
        var start = StartOf(row);
        var line = _line++;
        FormSpot Spot(float height, FormPlace? body = null, bool isLong = false, int halves = 0) =>
            new(new(left, y, width, height), body ?? new(start, 0, Math.Max(0, width - start - Right), height), line, IsLong: isLong, Halves: halves);
        switch (row.Kind)
        {
            case FormRowKind.Section:
                return Spot(Section);
            case FormRowKind.TableHead:
                return Spot(TableHead);
            case FormRowKind.Panel:
                // Its own space is less than a line's, and what's in it is to be under a title's text.
                (left, width) = (left + start - PanelInset, width - start + PanelInset);
                return Spot(_ruler.PanelHeight(row.Text!, width));
            case FormRowKind.Note:
                return Spot(NoteHeight(row, width - start - Right));
            case FormRowKind.Hint:
                return Spot(_ruler.HeightOf(row.Text!, Math.Max(60, width - start - Right), FormText.Help) + 8);
            case FormRowKind.Unset:
                return Spot(Names(row, width, _ruler, null));
            case FormRowKind.Value or FormRowKind.Compact when row is { Table: null, In: not { IsTight: true } }:
                // Beside its place in its list.
                var name = NameOf(row);
                var (columns, x) = (FormColumns.Across(width - start - Right), start + Math.Clamp(_ruler.WidthOf(name, FormText.Value) + 8, 28, 190));
                var (halves, isLong) = Want(row, columns);
                var wide = Math.Min(columns.Of(halves), width - x - Right);
                return Spot(Math.Max(Line, BodyHeight(row, wide, isLong) + 2), new(x, 1, wide, BodyHeight(row, wide, isLong)), isLong, halves);
            default:
                return Spot(Line);
        }
    }

    /// <summary>What a row's called: an element by its place in its list, from 1.</summary>
    public static string NameOf(FormRow row) => row.Kind == FormRowKind.Kind ? "Kind" : row.Field.Path.At is { } at ? $"{at + 1}." : row.Field.Label;

    private float NoteHeight(FormRow row, float width) => _ruler.HeightOf(row.Text!, Math.Max(60, width), FormText.Help) + 5 + (_ruler.HasFix(row) ? Line : 0);

    private float BodyHeight(FormRow row, float width, bool isLong) => row.Kind == FormRowKind.Compact ? Parts(row, width, _ruler, null) * Line - (Line - Inner)
        : isLong ? Math.Max(Inner, _ruler.HeightOf(TextOf(row.Field) + " ", Math.Max(60, width - 17), FormText.Value) + 6) : Inner;

    // ---- Across it -------------------------------------------------------------------------------------------------------

    /// <summary>Puts fields that follow each other across in lines, each with what's said of it under it, and returns where the last line ends.</summary>
    private float Across(ref int i, int to, float left, float width, float y)
    {
        var (depth, start) = (_rows[i].Depth, StartOf(_rows[i]));
        var columns = FormColumns.Across(width - start - Right);
        var line = new List<(int At, int Notes, int From, int Halves, int Room, bool IsLong)>();
        var next = 0;
        while (i < to && IsCell(_rows[i]) && _rows[i].Depth == depth)
        {
            var at = i++;
            while (i < to && _rows[i].Kind == FormRowKind.Note)
                i++;
            var (halves, isLong) = Want(_rows[at], columns);
            // What's said of one needs more room than a number does, which is no wider for it.
            var room = halves;
            if (i > at + 1)
                room = Math.Max(halves, columns.Holding(Enumerable.Range(at + 1, i - at - 1).Max(n => _ruler.WidthOf(_rows[n].Text!, FormText.Help)) / 2, 2));
            // Only two halves share a column: whatever has a whole one starts where one does, so that boxes line up down the form.
            if (room > 1 && next % 2 == 1)
                next++;
            if (next + room > columns.Count * 2)
            {
                y = End(y) + Between;
                next = 0;
            }
            line.Add((at, i - at - 1, next, halves, room, isLong));
            next += room;
        }
        return End(y) + Between;

        float End(float top)
        {
            // Ticks alone need no space for names over them.
            var name = line.All(c => IsBeside(_rows[c.At])) ? 0 : Name;
            var bottom = top;
            foreach (var (at, notes, from, halves, room, isLong) in line)
            {
                var (x, wide, all, row) = (left + start - Gutter + from * (columns.Half + FormColumns.Gap), columns.Of(halves), columns.Of(room), _rows[at]);
                var (over, height) = (IsBeside(row) ? 0 : Name, BodyHeight(row, wide, isLong));
                _spots[at] = new(new(x, top + name - over, all + Gutter, over + height), new(Gutter, over, wide, height), _line, true, isLong, halves);
                var end = _spots[at].Place.Bottom;
                for (var n = at + 1; n <= at + notes; n++)
                {
                    var tall = NoteHeight(_rows[n], all);
                    _spots[n] = new(new(x, end, all + Gutter, tall), new(Gutter, 0, all, tall), _line, true);
                    end += tall;
                }
                bottom = Math.Max(bottom, end);
            }
            _line++;
            line.Clear();
            return bottom;
        }
    }

    /// <summary>What a field's value reads as in its box.</summary>
    private string TextOf(FormField field) => _ruler.TypedIn(field) ?? (field.Type is { } type ? FieldText.Shown(field.Value, type) : "");

    /// <summary>How many half columns a field's box has a use for, and whether it's of several lines.</summary>
    private (int Halves, bool IsLong) Want(FormRow row, FormColumns columns)
    {
        if (_ruler.Held(row) is { Halves: > 0 } held)
            return (Math.Min(held.Halves, columns.Count * 2), held.IsLong);
        var (field, type) = (row.Field, row.Field.Type);
        // An element's name is beside it, and what's narrow enough to share a column has its name over it in as much.
        var halfHolds = !row.IsElement && _ruler.WidthOf(field.Label, FormText.Name) <= columns.Half;
        if (row.Kind == FormRowKind.Compact)
            return (columns.Holding(PartsOf(row, _ruler).Sum(p => p.Name + p.Least + PartGap) - PartGap, FormColumns.Most), false);
        if (row.Kind == FormRowKind.Nest)
            return (halfHolds ? 1 : 2, false);
        if (row.Kind == FormRowKind.Kind || type is null)
            return (2, false);
        switch (type.Kind)
        {
            case FieldKind.Whole or FieldKind.Number:
                return (halfHolds || row.IsElement ? 1 : 2, false);
            case FieldKind.Switch:
                return (_ruler.WidthOf(field.Label, FormText.Name) + Tick <= columns.Half ? 1 : 2, false);
            case FieldKind.Choice:
                return (halfHolds && type.Members.All(m => _ruler.WidthOf(FieldWords.Member(m), FormText.Value) + 32 <= columns.Half) ? 1 : 2, false);
            case FieldKind.Flags:
                return (columns.Holding(_ruler.WidthOf(string.Join(", ", FieldText.Flags(field.Value).Select(FieldWords.Member)), FormText.Value) + 34, 2), false);
            case FieldKind.Text when type.Words is { } words:
                var word = TextOf(field);
                return (columns.Holding(_ruler.WidthOf(Vocabulary.Of(words).FirstOrDefault(w => w.Value == word)?.Label ?? word, FormText.Value) + 34, 2), false);
            // Said with what it's the key of, a node's line say.
            case FieldKind.Key when type.KeyOf is not null && !field.Path.IsKey:
                return (Math.Min(4, columns.Count * 2), false);
            case FieldKind.Text:
                var text = TextOf(field);
                var wide = _ruler.WidthOf(text, FormText.Value) + 20;
                var most = Math.Min(4, columns.Count * 2);
                return field.Name is "text" or "description" || text.Contains('\n') || wide > columns.Of(most) ? (most, true) : (columns.Holding(wide, 2), false);
            case FieldKind.Numbers or FieldKind.Names or FieldKind.Key:
                return (columns.Holding(_ruler.WidthOf(TextOf(field), FormText.Value) + 20, 2), false);
            default:
                return (2, false);
        }
    }

    /// <summary>What a tick has before its name.</summary>
    public const int Tick = 24;

    // ---- Within a row ----------------------------------------------------------------------------------------------------

    private const int PartGap = 10;

    private static IEnumerable<(float Name, float Least, float Most)> PartsOf(FormRow row, IFormRuler ruler) => row.Parts.Select((part, i) =>
    {
        var kind = part.Type!.Kind;
        return (HasName(row, i) ? ruler.WidthOf(part.Label.ToLowerInvariant(), FormText.Name) + 6 : 0,
            kind switch { FieldKind.Link => 130f, FieldKind.Choice => 100f, FieldKind.Switch => 22f, _ => 52f }, kind switch { FieldKind.Link => 300f, FieldKind.Choice => 160f, FieldKind.Switch => 22f, _ => 76f });
    });

    /// <summary>Whether a part of a small object is named: all but a link or a choice that comes first, which says what the rest are of.</summary>
    public static bool HasName(FormRow row, int part) => part > 0 || row.Parts[part].Type!.Kind is not (FieldKind.Link or FieldKind.Choice);

    /// <summary>Puts a small object's parts in lines across a width, and returns how many it takes.</summary>
    /// <param name="place">Told of each part where its name goes and where its box does.</param>
    public static int Parts(FormRow row, float width, IFormRuler ruler, Action<int, FormPlace, FormPlace>? place)
    {
        var parts = PartsOf(row, ruler).ToList();
        var (x, line, first) = (0f, 0, 0);
        for (var i = 0; i <= parts.Count; i++)
        {
            if (i < parts.Count && (i == first || x + parts[i].Name + parts[i].Least <= width))
            {
                x += parts[i].Name + parts[i].Least + PartGap;
                continue;
            }
            // What's left of the line goes to those with a use for it.
            var (spare, at) = (Math.Max(0, width - x + PartGap), 0f);
            for (var j = first; j < i; j++)
            {
                var wide = Math.Min(parts[j].Most, parts[j].Least + spare);
                if (j == first && i == first + 1)
                    wide = Math.Min(wide, Math.Max(22, width - parts[j].Name));
                spare -= wide - parts[j].Least;
                place?.Invoke(j, new(at, line * Line, parts[j].Name, Inner), new(at + parts[j].Name, line * Line, wide, Inner));
                at += parts[j].Name + wide + PartGap;
            }
            if (i == parts.Count)
                break;
            (first, x) = (i, 0);
            line++;
            i--;
        }
        return line + 1;
    }

    /// <summary>What's before the names of the fields that aren't set.</summary>
    public const string NotSet = "Not set:";

    /// <summary>Puts the names of the fields that aren't set in lines, and returns how tall they are.</summary>
    public static float Names(FormRow row, float width, IFormRuler ruler, Action<int, FormPlace>? place)
    {
        const int height = 20;
        var start = StartOf(row);
        var (x, y) = (start + ruler.WidthOf(NotSet, FormText.Help) + 4, 2f);
        for (var i = 0; i < row.Parts.Count; i++)
        {
            var wide = ruler.WidthOf(row.Parts[i].Label, FormText.Help) + 13;
            if (x + wide > width - Right && x > start)
                (x, y) = (start - 6, y + height);
            place?.Invoke(i, new(x, y, wide, height));
            x += wide;
        }
        return y + height + 4;
    }

    // ---- A page's columns ------------------------------------------------------------------------------------------------

    /// <summary>Puts a section's columns side by side, as many as there's room for, and the rest in lines under those. Returns where the last ends.</summary>
    private float SideBySide(List<(FormColumn Column, int From, int To)> columns, float width, float y)
    {
        for (var at = 0; at < columns.Count;)
        {
            var line = new List<(FormColumn Column, int From, int To)> { columns[at++] };
            while (at < columns.Count && line.Sum(c => c.Column.Least + ColumnGap) + columns[at].Column.Least <= width)
                line.Add(columns[at++]);
            // What's left of the width goes to those that have a use for it, as evenly as they can take it.
            var wide = line.Select(c => Math.Min(c.Column.Least, width)).ToArray();
            for (var spare = width - wide.Sum() - ColumnGap * (line.Count - 1); spare > 1;)
            {
                var takers = Enumerable.Range(0, wide.Length).Where(i => wide[i] < Math.Min(line[i].Column.Most, width)).ToList();
                if (takers.Count == 0)
                    break;
                var share = spare / takers.Count;
                foreach (var i in takers)
                {
                    var more = Math.Min(share, Math.Min(line[i].Column.Most, width) - wide[i]);
                    (wide[i], spare) = (wide[i] + more, spare - more);
                }
            }
            var (x, bottom) = (0f, y);
            for (var c = 0; c < line.Count; c++)
            {
                bottom = Math.Max(bottom, Block(line[c].From, line[c].To, x, wide[c], y));
                x += wide[c] + ColumnGap;
            }
            y = bottom + 4;
        }
        return y;
    }
}
