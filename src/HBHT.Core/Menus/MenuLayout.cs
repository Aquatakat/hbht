using System.Globalization;
using System.Text;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>Something a menu draws: an element as it is now, or as it is in one of a list's rows. It's drawn as its look's box, then its image, then its text.</summary>
/// <param name="Element">The element's name.</param>
/// <param name="Row">Which row of a list it's in, or −1.</param>
/// <param name="Box">Where it is, in the menu's units.</param>
/// <param name="Inside">Where it is within its padding, which its image fills and its text begins at the top left of.</param>
/// <param name="Opacity">How solid it is, by its own opacity and those of what it's in.</param>
/// <param name="Text">Its text, laid out from (0, 0), or null for none.</param>
/// <param name="Font">The font of its text.</param>
/// <param name="FontScale">How many times its record's size the font is.</param>
/// <param name="IsChosen">Whether it's in the row the cursor is on.</param>
/// <param name="Clip">What it's cut to by what it's in, or null.</param>
/// <param name="ClipInside">What its image and text are cut to, which are in it themselves.</param>
public sealed record MenuPiece(string Element, int Row, ScreenRect Box, ScreenRect Inside, float Opacity, MenuLookRecord? Look, RecordId? Image, TextRun? Text, RecordId Font, float FontScale,
    bool IsChosen, ScreenRect? Clip, ScreenRect? ClipInside);

/// <summary>Where a row of a list is pointed at: from its start to the next one's, across the whole of the list.</summary>
public readonly record struct MenuRowPlace(string List, int Row, ScreenRect Place);

/// <summary>
/// Sizes and places what a menu shows, in whole units of the menu's own (docs/systems/menus.md#laying-out). It has no Godot in it and keeps nothing.
/// </summary>
/// <remarks>
/// Widths are settled first, from the screen in, as how tall a text is depends on how wide it is; then heights, from what's in an element out where it's as tall as that, and
/// from the screen in; then places. Each step looks at an element's insides once, or for a width that goes by its content, once for each such element it's in, so the time taken is
/// bounded by the elements, their rows and how deep they go, whatever a record says.
/// </remarks>
internal static class MenuLayout
{
    /// <summary>An element as it's laid out: what it's made of, and in a list, a row, which has no element.</summary>
    private sealed class Node(MenuPlan.Part? part, MenuElement element, int row)
    {
        public readonly MenuPlan.Part? Part = part;
        public readonly MenuElement Element = element;
        public readonly int Row = row;
        public readonly List<Node> In = [];
        public bool IsChosen;
        public string? Text;
        public TextRun? Run;
        public RecordId? Image;
        public (int Width, int Height) ImageSize;

        /// <summary>The width of its text's longest line, were it never wrapped.</summary>
        public int TextWidth;
        public int Width, Height, X, Y;
        public int? ContentHeight;

        /// <summary>Whether it's a list's row, which is as large as its list across and as what's in it along.</summary>
        public bool IsRow => Part is null && Row >= 0;
        public MenuSides Padding => Element.Padding ?? default;
        public MenuSides Margin => Element.Margin ?? default;
    }

    private static readonly MenuElement Plain = new();

    /// <summary>Lays a menu out on a screen, and puts what it draws in <paramref name="pieces"/>, in order, and its lists' rows in <paramref name="rows"/>.</summary>
    /// <param name="places">Has where every element that's there is, drawn or not, or null where no one asks.</param>
    public static void Lay(MenuPlan plan, IMenuModel model, Func<RecordId, (int Width, int Height)> imageSize, int width, int height, List<MenuPiece> pieces, List<MenuRowPlace> rows,
        List<MenuPlace>? places = null)
    {
        pieces.Clear();
        rows.Clear();
        places?.Clear();
        var screen = new Node(null, Plain, -1);
        Fill(screen, plan.Parts, new Scope(model, null, null, -1), imageSize);
        (screen.Width, screen.Height) = (Bound(width), Bound(height));
        Widths(screen);
        Heights(screen);
        Places(screen);
        Collect(screen, 1, null, pieces, rows);
        if (places is not null)
            Note(screen, true, places);
    }

    // ---- What's there ------------------------------------------------------------------------------------------------------

    /// <summary>What names mean where an element is: the model's values, and a row's.</summary>
    private readonly record struct Scope(IMenuModel Model, MenuListInfo? List, string? As, int Row)
    {
        public object? this[string name]
        {
            get
            {
                if (List is not null && name.StartsWith(As + ".", StringComparison.Ordinal))
                {
                    var own = name[(As!.Length + 1)..];
                    return List.Values.Any(v => v.Name == own) ? Model.Value(List.Name, Row, own) : null;
                }
                var known = MenuModels.Of(Model.Kind);
                return known.Value(name) is not null ? Model.Value(name) : known.List(name) is not null ? Model.Rows(name) : null;
            }
        }

        /// <summary>Whether a value holds something: a flag that's on, or a text, picture, number or list that isn't empty.</summary>
        public bool Holds(string name) => this[name] is not (null or false or 0 or "");
    }

    private static void Fill(Node node, List<MenuPlan.Part> parts, Scope scope, Func<RecordId, (int Width, int Height)> imageSize)
    {
        foreach (var part in parts)
        {
            var e = part.Element;
            if (e.Visible is { } gate && scope.Holds(gate.Bind) == gate.Inverted)
                continue;
            var made = new Node(part, e, node.Row) { IsChosen = node.IsChosen };
            node.In.Add(made);
            if (part.Layout is { } layout)
            {
                made.Text = TextOf(part.Text, scope);
                made.TextWidth = Longest(layout, made.Text);
            }
            if (e.Image is { } image && ((image.Bind is { } bind ? scope[bind] as RecordId? : null) ?? image.Given) is { Type: RecordTypes.Image } picture)
                (made.Image, made.ImageSize) = (picture, imageSize(picture));
            if (e.Rows is not { } rows)
            {
                Fill(made, part.Parts, scope, imageSize);
                continue;
            }
            if (MenuModels.Of(scope.Model.Kind).List(rows.Bind) is not { } list)
                continue;
            var (count, cursor) = (scope.Model.Rows(list.Name), list.HasCursor ? scope.Model.Cursor(list.Name) : -1);
            for (var i = 0; i < count; i++)
            {
                var row = new Node(null, Plain, i) { IsChosen = i == cursor };
                made.In.Add(row);
                Fill(row, part.Parts, new Scope(scope.Model, list, rows.As, i), imageSize);
            }
        }
    }

    private static string TextOf(IReadOnlyList<MenuTextPart> parts, Scope scope)
    {
        static string Said(object? value) => value switch { string s => s, int n => n.ToString(CultureInfo.InvariantCulture), _ => "" };
        if (parts is [var only])
            return only.IsName ? Said(scope[only.Text]) : only.Text;
        var text = new StringBuilder();
        foreach (var part in parts)
            text.Append(part.IsName ? Said(scope[part.Text]) : part.Text);
        return text.ToString();
    }

    private static int Longest(TextLayout layout, string text)
    {
        var (longest, width) = (0L, 0L);
        foreach (var c in text)
        {
            // A line's first space takes no room (TextLayout).
            if (c == '\n')
                width = 0;
            else if (c != ' ' || width > 0)
                width += layout.Advance(c);
            longest = Math.Max(longest, width);
        }
        return Bound(longest);
    }

    // ---- Sizes -------------------------------------------------------------------------------------------------------------

    // No record's numbers, nor many added up, go past a whole number's end.
    private static int Bound(long size) => (int)Math.Clamp(size, 0, MenuRecord.Furthest * 4);

    private static int Off(int offset) => Math.Clamp(offset, -MenuRecord.Furthest, MenuRecord.Furthest);

    private static int Clamp(long size, int least, int? most) => Math.Max(Bound(Math.Min(size, most ?? int.MaxValue)), Math.Min(Bound(least), MenuRecord.Furthest));

    private static int Share(float percent, int room) => float.IsFinite(percent) ? Bound((long)Math.Floor(Math.Clamp((double)percent, 0, 1000) / 100 * room + 0.001)) : 0;

    private static bool Is(MenuSize? size, MenuSizeKind kind) => (size?.Kind ?? MenuSizeKind.Content) == kind;

    private static int Across(MenuSides s) => Off(s.Left) + Off(s.Right);

    private static int Down(MenuSides s) => Off(s.Top) + Off(s.Bottom);

    private static bool IsStack(Node node, MenuStack way) => node.Element.Stack == way;

    private static int Gaps(Node node) => Bound((long)Math.Min(Bound(node.Element.Gap), MenuRecord.Furthest) * Math.Max(0, node.In.Count - 1));

    /// <summary>How wide an element is in some room, its margins left out of it. One that goes by its content is no wider than there's room for.</summary>
    private static int WidthIn(Node node, int room, bool asContent = false)
    {
        var e = node.Element;
        var free = Bound(room - Across(node.Margin));
        return Clamp((e.Width?.Kind ?? MenuSizeKind.Content) switch
        {
            MenuSizeKind.Pixels => (long)e.Width!.Value.Value,
            // Neither can be worked out in what goes by its content, which only a menu that's refused asks for.
            MenuSizeKind.Share => asContent ? 0 : Share(e.Width!.Value.Value, room),
            MenuSizeKind.Fill when !asContent => free,
            _ => ContentWidth(node, Clamp(free, e.MinWidth, e.MaxWidth)),
        }, e.MinWidth, e.MaxWidth);
    }

    /// <summary>How wide what's in an element is, in no more than a width.</summary>
    private static int ContentWidth(Node node, int most)
    {
        var (e, sides) = (node.Element, Across(node.Padding));
        var room = Bound(most - sides);
        long width = node.ImageSize.Width;
        if (node.Text is not null)
            width = Math.Max(width, e.Wrap || e.Ellipsis ? Math.Min(node.TextWidth, room) : node.TextWidth);
        if (IsStack(node, MenuStack.Row))
            width = Math.Max(width, RowWidths(node, room, null));
        else
        {
            foreach (var child in node.In)
                width = Math.Max(width, WidthIn(child, room, asContent: true) + (long)Across(child.Margin));
        }
        return Bound(width + sides);
    }

    /// <summary>
    /// The widths of what stands side by side: what goes by its content has what's left of the room by those before it, and what fills shares what the rest leave, the odd pixels
    /// to the first. Returns how wide they are together, with <paramref name="set"/> null for what goes by its content, where what fills is as wide as its own.
    /// </summary>
    private static int RowWidths(Node node, int room, Action<Node, int>? set)
    {
        var asContent = set is null;
        long used = Gaps(node);
        var fills = 0;
        foreach (var child in node.In)
        {
            used += Across(child.Margin);
            if (!asContent && Is(child.Element.Width, MenuSizeKind.Fill))
                fills++;
            // What has a size of its own has it first.
            else if (Is(child.Element.Width, MenuSizeKind.Pixels) || Is(child.Element.Width, MenuSizeKind.Share))
                used += Given(child);
        }
        foreach (var child in node.In)
        {
            if (Is(child.Element.Width, MenuSizeKind.Pixels) || Is(child.Element.Width, MenuSizeKind.Share))
            {
                set?.Invoke(child, Given(child));
                continue;
            }
            if (!asContent && Is(child.Element.Width, MenuSizeKind.Fill))
                continue;
            var width = WidthIn(child, Bound(room - used + Across(child.Margin)), asContent);
            used += width;
            set?.Invoke(child, width);
        }
        if (fills > 0)
        {
            var left = Bound(room - used);
            foreach (var child in node.In.Where(c => Is(c.Element.Width, MenuSizeKind.Fill)))
            {
                var share = (left + fills - 1) / fills--;
                left -= share;
                set!(child, Clamp(share, child.Element.MinWidth, child.Element.MaxWidth));
            }
        }
        return Bound(used);

        int Given(Node child) => WidthIn(child, room, asContent);
    }

    private static void Widths(Node node)
    {
        var room = Bound(node.Width - Across(node.Padding));
        if (IsStack(node, MenuStack.Row))
            RowWidths(node, room, static (child, width) => child.Width = width);
        else
        {
            foreach (var child in node.In)
                child.Width = child.IsRow ? room : WidthIn(child, room);
        }
        foreach (var child in node.In)
            Widths(child);
    }

    /// <summary>How tall what's in an element is, once its width is settled.</summary>
    private static int ContentHeight(Node node)
    {
        if (node.ContentHeight is { } known)
            return known;
        var (e, room) = (node.Element, Bound(node.Width - Across(node.Padding)));
        long height = node.ImageSize.Height;
        if (node.Text is { } text && node.Part!.Layout is { } layout)
        {
            node.Run = Print(layout, e, text, room);
            height = Math.Max(height, node.Run.Height);
        }
        var isColumn = IsStack(node, MenuStack.Column);
        long along = isColumn ? Gaps(node) : 0;
        foreach (var child in node.In)
        {
            var outer = HeightIn(child, 0, asContent: true) + (long)Down(child.Margin);
            along = isColumn ? along + outer : Math.Max(along, outer);
        }
        return (node.ContentHeight = Bound(Math.Max(height, along) + Down(node.Padding))).Value;
    }

    private static int HeightIn(Node node, int room, bool asContent = false)
    {
        var e = node.Element;
        return Clamp((e.Height?.Kind ?? MenuSizeKind.Content) switch
        {
            MenuSizeKind.Pixels => (long)e.Height!.Value.Value,
            MenuSizeKind.Share => asContent ? 0 : Share(e.Height!.Value.Value, room),
            MenuSizeKind.Fill when !asContent => room - Down(node.Margin),
            _ => ContentHeight(node),
        }, e.MinHeight, e.MaxHeight);
    }

    private static void Heights(Node node)
    {
        ContentHeight(node);
        var room = Bound(node.Height - Down(node.Padding));
        if (IsStack(node, MenuStack.Column))
        {
            long used = Gaps(node);
            var fills = 0;
            foreach (var child in node.In)
            {
                used += Down(child.Margin);
                if (Is(child.Element.Height, MenuSizeKind.Fill))
                    fills++;
                else
                    used += child.Height = HeightIn(child, room);
            }
            var left = Bound(room - used);
            foreach (var child in fills == 0 ? [] : node.In.Where(c => Is(c.Element.Height, MenuSizeKind.Fill)))
            {
                var share = (left + fills - 1) / fills--;
                left -= share;
                child.Height = Clamp(share, child.Element.MinHeight, child.Element.MaxHeight);
            }
        }
        else
        {
            foreach (var child in node.In)
                child.Height = child.IsRow ? room : HeightIn(child, room);
        }
        foreach (var child in node.In)
            Heights(child);
    }

    /// <summary>A text laid out from (0, 0) in a width: wrapped there and cut there, or on a line for each it has, each cut short if that's asked, and each where it's lined up.</summary>
    private static TextRun Print(TextLayout layout, MenuElement e, string text, int width)
    {
        if (text.Length == 0)
            return new TextRun([], 0);
        if (e.Ellipsis && !e.Wrap)
            text = string.Join('\n', text.Split('\n').Select(l => layout.Fit(l, width)));
        var run = layout.Print(text, 0, 0, new ScreenRect(0, 0, e.Wrap ? Math.Max(width, 1) : int.MaxValue / 2, int.MaxValue / 2), TextColor);
        if (e.TextAlign == MenuTextAlign.Left || run.Glyphs.Count == 0)
            return run;
        var line = layout.LineHeight();
        var ends = new Dictionary<int, int>();
        foreach (var g in run.Glyphs)
            ends[g.Y / line] = Math.Max(ends.GetValueOrDefault(g.Y / line), g.X + g.Width);
        return run with
        {
            Glyphs = [.. run.Glyphs.Select(g => g with { X = g.X + (int)Math.Floor((width - ends[g.Y / line]) * (e.TextAlign == MenuTextAlign.Center ? 0.5 : 1)) })],
        };
    }

    /// <summary>What a run's glyphs are laid out in, which a view draws in the piece's colour instead (<see cref="PlacedGlyph.HasOwnColor"/>).</summary>
    private static readonly Rgba TextColor = new(255, 255, 255, 255);

    // ---- Places ------------------------------------------------------------------------------------------------------------

    /// <summary>A share of some room, on the pixel it falls in: half a pixel off the middle goes left and up, as the original's division has it.</summary>
    private static int Part(float share, long room) => float.IsFinite(share) ? (int)Math.Clamp(Math.Floor(share * (double)room + 0.001), -MenuRecord.Furthest * 4, MenuRecord.Furthest * 4) : 0;

    private static void Places(Node node)
    {
        var (e, padding) = (node.Element, node.Padding);
        var (left, top) = (node.X + Off(padding.Left), node.Y + Off(padding.Top));
        var (width, height) = (Bound(node.Width - Across(padding)), Bound(node.Height - Down(padding)));
        var pen = 0L;
        if (e.Stack is { } stack)
        {
            var isRow = stack == MenuStack.Row;
            var align = e.Align ?? default;
            long used = Gaps(node);
            foreach (var child in node.In)
                used += isRow ? child.Width + Across(child.Margin) : child.Height + Down(child.Margin);
            pen = isRow ? Part(align.X, width - used) : Part(align.Y, height - used);
            foreach (var child in node.In)
            {
                var (w, h) = (child.Width + Across(child.Margin), child.Height + Down(child.Margin));
                Put(child, isRow ? (int)pen : Part(align.X, width - w), isRow ? Part(align.Y, height - h) : (int)pen);
                pen = Math.Clamp(pen + (isRow ? w : h) + Math.Min(Bound(e.Gap), MenuRecord.Furthest), int.MinValue / 4, int.MaxValue / 4);
            }
        }
        else
        {
            foreach (var child in node.In)
            {
                var at = child.Element.At ?? default;
                var pivot = child.Element.Pivot ?? at;
                Put(child, Place(at.X, pivot.X, width, child.Width + Across(child.Margin)), Place(at.Y, pivot.Y, height, child.Height + Down(child.Margin)));
            }
        }
        foreach (var child in node.In)
            Places(child);

        // One and the same share of the room and of itself, rounded once.
        static int Place(float at, float pivot, int room, int size) => !float.IsFinite(at) || !float.IsFinite(pivot) ? 0
            : (int)Math.Clamp(Math.Floor((double)at * room - (double)pivot * size + 0.001), -MenuRecord.Furthest * 4, MenuRecord.Furthest * 4);

        void Put(Node child, int x, int y)
        {
            child.X = left + x + Off(child.Margin.Left) + Off(child.Element.X);
            child.Y = top + y + Off(child.Margin.Top) + Off(child.Element.Y);
        }
    }

    // ---- What's drawn ------------------------------------------------------------------------------------------------------

    private static void Collect(Node node, float opacity, ScreenRect? clip, List<MenuPiece> pieces, List<MenuRowPlace> rows)
    {
        var e = node.Element;
        opacity *= e.Opacity is { } own ? own >= 0 ? Math.Min(own, 1) : 0 : 1;
        // Nothing of it is drawn, or can be pointed at.
        if (opacity <= 0)
            return;
        var box = BoxOf(node);
        var inside = new ScreenRect(box.Left + Off(node.Padding.Left), box.Top + Off(node.Padding.Top), box.Right - Off(node.Padding.Right), box.Bottom - Off(node.Padding.Bottom));
        var within = !e.Clip ? clip : clip is not { } outer ? box
            : new ScreenRect(Math.Max(outer.Left, box.Left), Math.Max(outer.Top, box.Top), Math.Min(outer.Right, box.Right), Math.Min(outer.Bottom, box.Bottom));
        if (node.Part is { } part && (part.Look is { Box: not null } or { Slices: not null } || node.Image is not null || node.Run is { Glyphs.Count: > 0 }))
            pieces.Add(new MenuPiece(part.Name, node.Row, box, inside, opacity, part.Look, node.Image, node.Run, part.Font, part.FontScale, node.IsChosen, clip, within));
        if (e.Rows is not null)
            Rows(node, inside, within, rows);
        foreach (var child in node.In)
            Collect(child, opacity, within, pieces, rows);
    }

    /// <summary>Notes where everything is, each after what it's in and what's drawn before it.</summary>
    private static void Note(Node node, bool isSeen, List<MenuPlace> places)
    {
        isSeen &= !(node.Element.Opacity <= 0);
        if (node.Part is { } part)
            places.Add(new MenuPlace(part.Name, node.Row, BoxOf(node), isSeen));
        foreach (var child in node.In)
            Note(child, isSeen, places);
    }

    private static ScreenRect BoxOf(Node node) => new(node.X, node.Y, node.X + node.Width, node.Y + node.Height);

    private static void Rows(Node list, ScreenRect inside, ScreenRect? clip, List<MenuRowPlace> rows)
    {
        for (var i = 0; i < list.In.Count; i++)
        {
            var row = list.In[i];
            var next = i + 1 < list.In.Count ? list.In[i + 1] : null;
            // What's between two rows is the first's, so that there's nowhere among them that's on neither.
            var place = IsStack(list, MenuStack.Row) ? new ScreenRect(row.X, inside.Top, next?.X ?? row.X + row.Width, inside.Bottom)
                : new ScreenRect(inside.Left, row.Y, inside.Right, next?.Y ?? row.Y + row.Height);
            if (clip is { } c)
                place = new ScreenRect(Math.Max(c.Left, place.Left), Math.Max(c.Top, place.Top), Math.Min(c.Right, place.Right), Math.Min(c.Bottom, place.Bottom));
            if (place.Right > place.Left && place.Bottom > place.Top)
                rows.Add(new MenuRowPlace(list.Part!.Element.Rows!.Bind, row.Row, place));
        }
    }
}
