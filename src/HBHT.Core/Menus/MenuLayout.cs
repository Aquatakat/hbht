using System.Globalization;
using System.Text;
using HBHT.Core.Controls;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// Something a menu draws: an element as it was laid out, or as it is in one of a list's rows. It's drawn as its look's box, then its image, then the minimap, then its text, where
/// <see cref="MenuRun.DrawnOf"/> says it is now.
/// </summary>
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
    bool IsChosen, ScreenRect? Clip, ScreenRect? ClipInside)
{
    /// <summary>What it's drawn wherever that goes: itself, or the nearest it's in that isn't simply drawn where it's laid out. Null for neither.</summary>
    internal MenuMover? Mover { get; init; }

    /// <summary>The buttons in its text, by their place in its insets.</summary>
    public IReadOnlyList<MenuButton> Buttons { get; init; } = [];

    /// <summary>How large its image is at a scale of its own, or null for as large as the element.</summary>
    internal (float Width, float Height)? ImageSize { get; init; }

    /// <summary>What it's cut to, and what its image and text are, where what does that is moved itself.</summary>
    internal MenuClip? Cut { get; init; }
    internal MenuClip? CutInside { get; init; }

    /// <summary>The minimap, for an element that shows it.</summary>
    internal MenuMinimap? Map { get; init; }

    /// <summary>Whether what moves it is its own, so that its size, its turn and its tint are too.</summary>
    internal bool MovesItself { get; init; }
}

/// <summary>An element that cuts off what's in it at its edges, wherever those are now.</summary>
internal sealed class MenuClip(ScreenRect box, MenuMover? mover, bool movesItself, MenuClip? above)
{
    public MenuMover? Mover => mover;

    /// <summary>Its edges now, within those it's in.</summary>
    public MenuRect Now { get; private set; }

    private static readonly MenuRect Everywhere = new(-MenuRecord.Furthest * 4, -MenuRecord.Furthest * 4, MenuRecord.Furthest * 4, MenuRecord.Furthest * 4);
    private bool _isJoined;
    private MenuClip? _joined;

    /// <summary>Has it cut as another does from now on, or not at all.</summary>
    public void JoinTo(MenuClip? other) => (_isJoined, _joined) = (true, other);

    /// <summary>Works its edges out, once those of what it's in have been.</summary>
    /// <param name="onQuarters">Whether they go on quarters of a unit.</param>
    public void Step(bool onQuarters)
    {
        if (_isJoined)
        {
            Now = _joined?.Now ?? Everywhere;
            return;
        }
        Now = MenuDrawn.Moved(box, mover, movesItself, onQuarters);
        if (above is not null)
            Now = Now.Within(above.Now);
    }
}

/// <summary>Where a row of a list is pointed at: from its start to the next one's, across the whole of the list.</summary>
public readonly record struct MenuRowPlace(string List, int Row, ScreenRect Place)
{
    /// <summary>What it's wherever that goes, or null for where it's laid out.</summary>
    internal MenuMover? Mover { get; init; }

    /// <summary>What it's cut to besides, where anything in the menu moves.</summary>
    internal MenuClip? Cut { get; init; }

    /// <summary>Whether a point is on it as it's drawn now.</summary>
    internal bool IsAt(float x, float y)
    {
        if (Mover is { Opacity: <= 0 } || Cut?.Now is { } cut && !(x >= cut.Left && x < cut.Right && y >= cut.Top && y < cut.Bottom))
            return false;
        (x, y) = (x - (Mover?.Dx ?? 0), y - (Mover?.Dy ?? 0));
        return x >= Place.Left && x < Place.Right && y >= Place.Top && y < Place.Bottom;
    }
}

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
        /// <summary>How its text is measured, with its buttons.</summary>
        public TextLayout? Layout;
        public IReadOnlyList<MenuButton> Buttons = [];
        public TextRun? Run;
        public RecordId? Image;
        public (int Width, int Height) ImageSize;
        /// <summary>How large its image is drawn, where it's at a scale of its own.</summary>
        public (float Width, float Height)? Scaled;

        /// <summary>Its element's sizes and offsets as they are now.</summary>
        public MenuSize? AskedWidth, AskedHeight;
        public int MinWidth, MinHeight, OffX, OffY;
        public int? MaxWidth, MaxHeight;
        /// <summary>How solid it is, but for what's worked out as it's drawn.</summary>
        public float Opacity = 1;
        public MenuMover? Mover;
        public MenuChanger? Changer;
        public Scrolling? Scrolling;

        /// <summary>What a press on it asks for, and the list whose row it's in.</summary>
        public MenuCommandInfo? Command;
        public string? List;

        /// <summary>For a row that's known by something wherever it goes, that, and the list it's in.</summary>
        public object? Key;
        public Node? Holder;

        /// <summary>Whether what it's in has changed, so that it has nothing to come from.</summary>
        public bool IsNew;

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

    /// <summary>Lays a menu out on a screen.</summary>
    /// <param name="imageSize">How many pixels an image is, before it's scaled.</param>
    public static void Lay(MenuPlan plan, IMenuModel model, Func<RecordId, (int Width, int Height)> imageSize, ButtonPrompts prompts, int width, int height, Laid laid)
    {
        laid.Clear();
        var screen = new Node(null, Plain, -1);
        Fill(screen, plan.Parts, new Scope(model, null, null, -1, laid.Since.Scrollers), (imageSize, prompts), plan.Scale, null, laid);
        (screen.Width, screen.Height) = (Bound(width), Bound(height));
        Widths(screen);
        Heights(screen);
        Places(screen);
        for (var i = 0; i < laid.Movers.Count; i++)
        {
            if (laid.Nodes[i] is (Node node, Node holder))
                Place(laid.Movers[i], node, holder);
        }
        Collect(screen, 1, null, null, laid);
        if (laid.Places is not null)
            Note(screen, true, null, laid.Places);

        // Where each is in what it's in, whose own moves are its own.
        static void Place(MenuMover mover, Node node, Node holder)
        {
            mover.Go(MenuChannel.X, node.X - holder.X);
            mover.Go(MenuChannel.Y, node.Y - holder.Y);
            mover.Go(MenuChannel.Width, node.Width);
            mover.Go(MenuChannel.Height, node.Height);
            if (node.Changer is { } changer)
                (changer.X, changer.Y) = (holder.X, holder.Y);
        }
    }

    /// <summary>What a layout goes on from.</summary>
    /// <param name="Before">The last, for what changes, or null for one that starts afresh.</param>
    /// <param name="IsSeen">Whether that was there to be seen.</param>
    /// <param name="From">The tick that what's otherwise sets out at.</param>
    /// <param name="IsAtOnce">Whether its lists are at their cursors at once.</param>
    internal readonly record struct Passed(Laid? Before, bool IsSeen, int From, bool IsAtOnce, MenuScrollers Scrollers);

    /// <summary>What a menu comes to on a screen, in the lists of whoever has it laid out.</summary>
    /// <param name="maps">What shows the minimap, by the elements' names.</param>
    /// <param name="places">Has where every element that's there is, drawn or not, or null where no one asks.</param>
    internal sealed class Laid(IReadOnlyList<MenuMinimap> maps, List<MenuPlace>? places)
    {
        /// <summary>What it draws, in order.</summary>
        public List<MenuPiece> Pieces { get; } = [];

        /// <summary>Its lists' rows.</summary>
        public List<MenuRowPlace> Rows { get; } = [];

        public List<MenuPlace>? Places => places;

        /// <summary>What it goes on from, which is to be said before each layout.</summary>
        public Passed Since { get; set; } = new(null, false, 0, true, new MenuScrollers());

        /// <summary>What isn't simply drawn where it's laid out, each after what it's in, and by their places, the nodes that are its own and what it's in's, which what scrolls a list's rows has none of.</summary>
        public List<MenuMover> Movers { get; } = [];
        public List<(object Node, object In)?> Nodes { get; } = [];

        /// <summary>What keeps what it showed as it changes, each after what it's in.</summary>
        public List<MenuChanger> Changers { get; } = [];

        /// <summary>What can be pressed, in the order it's drawn.</summary>
        public List<MenuPressPlace> Presses { get; } = [];

        /// <summary>The windows of the lists that scroll.</summary>
        public List<(MenuScroller Scroller, MenuClip Window, MenuMover Mover)> Windows { get; } = [];

        /// <summary>What cuts off what's in it, each after what it's in. Empty where nothing moves.</summary>
        public List<MenuClip> Clips { get; } = [];

        public MenuMinimap? MapOf(string element) => maps.FirstOrDefault(m => m.Name == element);

        public void Clear()
        {
            Pieces.Clear();
            Rows.Clear();
            places?.Clear();
            Movers.Clear();
            Nodes.Clear();
            Changers.Clear();
            Presses.Clear();
            Windows.Clear();
            Clips.Clear();
        }
    }

    // ---- What's there ------------------------------------------------------------------------------------------------------

    /// <summary>What names mean where an element is: the model's values, and a row's.</summary>
    private readonly record struct Scope(IMenuModel Model, MenuListInfo? List, string? As, int Row, MenuScrollers? Scrollers = null)
    {
        public object? this[string name]
        {
            get
            {
                if (List is not null && name.StartsWith(As + ".", StringComparison.Ordinal))
                {
                    var own = name[(As!.Length + 1)..];
                    return List.Values.Any(v => v.Name == own) ? Model.Value(List.Name, Row, own) : List.HasCursor && own == MenuModels.Chosen ? Row == Model.Cursor(List.Name) : null;
                }
                var known = Model.Declared;
                return known.Value(name) is { } value ? known.OfLists.Contains(value) ? Scrollers?.IsMore(name) == true : Model.Value(name) : known.List(name) is not null ? Model.Rows(name) : null;
            }
        }

        /// <summary>Whether a value holds something: a flag that's on, or a text, picture, number or list that isn't empty.</summary>
        private bool Holds(string name) => this[name] is not (null or false or 0 or 0f or "");

        /// <summary>Whether what goes by a gate is there.</summary>
        public bool Opens(MenuGate gate)
        {
            if (gate.Is is not { } can)
                return Holds(gate.Bind) != gate.Inverted;
            var value = this[gate.Bind];
            return (value is string its ? can.Contains(its) : value is int or float or bool && can.Any(n => MenuBinding.Number(value) == MenuGate.NumberOf(n))) != gate.Inverted;
        }

        public bool Is(MenuValue<bool>? value) => value is { } its && (its.Bind is { } bind ? MenuBinding.Number(this[bind]) != 0 : its.Given == true);

        public int? Whole(MenuValue<int>? value) => value is not { } its ? null
            : its.Bind is { } bind ? (int)Math.Clamp(MathF.Round(MenuBinding.At(its, MenuBinding.Number(this[bind])), MidpointRounding.AwayFromZero), -MenuRecord.Furthest * 4, MenuRecord.Furthest * 4) : its.Given;

        public MenuSize? Size(MenuValue<MenuSize>? value)
        {
            if (value is not { Bind: { } bind } its)
                return value?.Given;
            var size = MenuBinding.At(its, MenuBinding.Number(this[bind]));
            return size.Kind == MenuSizeKind.Pixels ? size with { Value = Math.Clamp(MathF.Round(size.Value, MidpointRounding.AwayFromZero), 0, MenuRecord.Furthest) } : size;
        }

        /// <summary>A number of an element's own, or null for one that goes by a moving value, whose is asked for as it's drawn.</summary>
        public float? Now(MenuValue<float>? value, float otherwise)
        {
            if (value is not { } its)
                return otherwise;
            if (its.Bind is not { } bind)
                return MenuBinding.Finite(its.Given ?? otherwise);
            return IsMoving(bind) ? null : MenuBinding.At(its, MenuBinding.Number(this[bind]));
        }

        public bool IsMoving(string name) => Model.Declared.Value(name) is { IsMoving: true };
    }

    /// <summary>What an element is moved by, with where each part of it is to be but its place, which isn't known yet.</summary>
    private static MenuMover MoverOf(MenuPlan.Part part, Node node, MenuMover? above, Scope scope)
    {
        var (e, mover) = (part.Element, new MenuMover(part, node.Row, above, node.Key) { IsNew = node.IsNew });
        Go(MenuChannel.ShiftX, e.Shift?.X, 0);
        Go(MenuChannel.ShiftY, e.Shift?.Y, 0);
        Go(MenuChannel.Angle, e.Orbit?.Angle, 0);
        Go(MenuChannel.Radius, e.Orbit?.Radius, 0);
        Go(MenuChannel.RadiusDown, e.Orbit?.RadiusDown ?? e.Orbit?.Radius, 0);
        Go(MenuChannel.Turn, e.Turn, 0);
        // One that isn't is in the pieces' own.
        Go(MenuChannel.Opacity, part.Fades ? e.Opacity : null, 1);
        if (e.Tint is { Bind: { } bind } tint)
        {
            if (scope.IsMoving(bind))
                mover.Follow(tint);
            else
                mover.Go(MenuBinding.At(tint, MenuBinding.Number(scope[bind])));
        }
        else
            mover.Go(MenuBinding.Parts(e.Tint?.Given ?? new Rgba(255, 255, 255, 255)));
        return mover;

        void Go(MenuChannel channel, MenuValue<float>? value, float otherwise)
        {
            if (scope.Now(value, otherwise) is { } now)
                mover.Go(channel, now);
            else
                mover.Follow(channel, value!.Value);
        }
    }

    /// <summary>Whether an element that shows the minimap has it whole, there or not.</summary>
    public static bool IsWhole(MenuPlan.Part part, IMenuModel model) => new Scope(model, null, null, -1).Is(part.Element.Map?.Whole);

    private static void Fill(Node node, List<MenuPlan.Part> parts, Scope scope, (Func<RecordId, (int Width, int Height)> ImageSize, ButtonPrompts Prompts) from, float scale, MenuMover? above, Laid laid)
    {
        foreach (var part in parts)
        {
            var e = part.Element;
            if (e.Visible is { } gate && !scope.Opens(gate))
                continue;
            var made = new Node(part, e, node.Row)
            {
                IsChosen = node.IsChosen, AskedWidth = scope.Size(e.Width), AskedHeight = scope.Size(e.Height), MinWidth = scope.Whole(e.MinWidth) ?? 0, MinHeight = scope.Whole(e.MinHeight) ?? 0,
                MaxWidth = scope.Whole(e.MaxWidth), MaxHeight = scope.Whole(e.MaxHeight), OffX = scope.Whole(e.X) ?? 0, OffY = scope.Whole(e.Y) ?? 0,
                Opacity = part.Fades ? 1 : scope.Now(e.Opacity, 1) ?? 1,
                Key = node.Key, IsNew = node.IsNew, List = node.List,
            };
            node.In.Add(made);
            if (part.Element.Change is { } change)
            {
                // What it goes by says whether it's new itself, and what goes with it then is.
                object?[] values = [.. change.On.Take(MenuChange.Most).Select(name => scope[name])];
                made.IsNew |= MenuChanger.IsOther(part, node.Row, node.Key, values, laid.Since.Before);
                made.Changer = new MenuChanger(part, node.Row, node.Key, values, made.Mover = MoverOf(part, made, above, scope));
                if (!node.IsNew)
                    made.Changer.GoOn(laid.Since.Before, laid.Since.IsSeen, laid.Since.From);
                laid.Changers.Add(made.Changer);
            }
            else if (part.Moves || part.Fades)
                made.Mover = MoverOf(part, made, above, scope);
            if (e.Press is { } press && scope.Model.Declared.Command(press) is { } command && (command.Takes != MenuCommandTakes.Row || command.List == node.List))
                made.Command = command;
            if (made.Mover is { } mover)
            {
                laid.Movers.Add(mover);
                // One in a row that's known goes from where that was in the list to where it is.
                laid.Nodes.Add((made, node.IsRow && node.Key is not null ? node.Holder! : node));
            }
            if (part.Layout is { } layout)
            {
                List<MenuButton>? buttons = part.Buttons.Count > 0 ? [] : null;
                made.Text = TextOf(part.Text, scope, action => ButtonIn(part, action, buttons!));
                (made.Layout, made.Buttons) = buttons is { Count: > 0 } ? (layout.With([.. buttons.Select(b => new TextInset(b.Width, b.Height))]), buttons) : (layout, []);
                made.TextWidth = Longest(made.Layout, made.Text);
            }
            if (e.Image is { } image && ((image.Bind is { } bind ? scope[bind] as RecordId? : null) ?? image.Given) is { Type: RecordTypes.Image } picture)
            {
                var (its, own) = (from.ImageSize(picture), e.Scale is { } times ? scale * Math.Clamp(MenuBinding.Finite(times), 0, MenuRecord.Furthest) : scale);
                (made.Image, made.ImageSize) = (picture, (Rounded(its.Width * own), Rounded(its.Height * own)));
                if (e is { Scale: not null, Width: null, Height: null })
                    made.Scaled = (its.Width * own, its.Height * own);
            }
            if (e.Rows is not { } rows)
            {
                Fill(made, part.Parts, scope, from, scale, made.Mover ?? above, laid);
                continue;
            }
            if (scope.Model.Declared.List(rows.Bind) is not { } list)
                continue;
            var (count, cursor) = (scope.Model.Rows(list.Name), list.HasCursor ? scope.Model.Cursor(list.Name) : -1);
            if (e is { Scroll: not null, Stack: MenuStack.Column })
            {
                var scroller = laid.Since.Scrollers.For(part, list.Name, out var isNew);
                made.Scrolling = new Scrolling(scroller, part, count, cursor, isNew || made.IsNew || laid.Since.IsAtOnce || !laid.Since.IsSeen, laid, new MenuMover(part, node.Row, made.Mover ?? above, null, scroller),
                    [from.Prompts.Version, .. part.OtherNames.Select(name => scope[name])], (i, name) => ScopeOf(i)[name], RowOf);
                continue;
            }
            for (var i = 0; i < count; i++)
                made.In.Add(RowOf(i, made.Mover ?? above, laid));

            Scope ScopeOf(int i) => new(scope.Model, list, rows.As, i, scope.Scrollers);

            Node RowOf(int i, MenuMover? within, Laid into)
            {
                var row = new Node(null, Plain, i) { IsChosen = i == cursor, List = list.Name, Key = list.Key is { } key ? scope.Model.Value(list.Name, i, key) : null, Holder = made, IsNew = made.IsNew };
                Fill(row, part.Parts, ScopeOf(i), from, scale, within, into);
                return row;
            }
        }

        // A button is a character of the text's, and one that's bound to nothing is what its control is called.
        string ButtonIn(MenuPlan.Part part, string action, List<MenuButton> there)
        {
            if (!part.Buttons.Contains(action))
                return "";
            if (MenuButton.Of(action, part, from.Prompts, from.ImageSize) is not { } button)
                return GameControls.Find(action)?.Label ?? "";
            if (there.FindIndex(b => b.Name == button.Name) is >= 0 and var same)
                return TextLayout.Inset(same).ToString();
            there.Add(button);
            return TextLayout.Inset(there.Count - 1).ToString();
        }

        static int Rounded(float size) => Bound((long)MathF.Round(size, MidpointRounding.AwayFromZero));
    }

    /// <summary>A list that scrolls, as it's laid out: its rows are measured once it's known how wide they are, and those in sight are made once it's known how tall it is.</summary>
    /// <param name="about">What the rows' heights go by besides their own values.</param>
    /// <param name="value">A row's value, by what an element calls it.</param>
    /// <param name="rowOf">Makes a row.</param>
    private sealed class Scrolling(MenuScroller scroller, MenuPlan.Part part, int count, int cursor, bool isAtOnce, Laid laid, MenuMover mover, object?[] about, Func<int, string, object?> value, Func<int, MenuMover?, Laid, Node> rowOf)
    {
        public MenuScroller Scroller => scroller;
        public MenuMover Mover => mover;

        public void Measure(Node node)
        {
            var room = Bound(node.Width - Across(node.Padding));
            scroller.Begin(count, Math.Min(Bound(node.Element.Gap), MenuRecord.Furthest), [room, .. about]);
            var said = new object?[part.RowNames.Count];
            Laid? aside = null;
            Func<int, int> height = row =>
            {
                aside ??= new Laid([], null) { Since = laid.Since with { Before = null } };
                var made = rowOf(row, null, aside);
                made.Width = room;
                Widths(made);
                return HeightIn(made, 0, asContent: true);
            };
            for (var i = 0; i < count; i++)
            {
                for (var j = 0; j < said.Length; j++)
                    said[j] = value(i, part.RowNames[j]);
                scroller.Measure(i, said, height);
            }
        }

        public void Show(Node node)
        {
            scroller.Settle(Bound(node.Height - Down(node.Padding)), cursor, isAtOnce, laid.Since.From);
            laid.Movers.Add(mover);
            laid.Nodes.Add(null);
            var room = Bound(node.Width - Across(node.Padding));
            for (var i = 0; i < scroller.Shown.Count; i++)
            {
                var row = rowOf(scroller.Shown.First + i, mover, laid);
                row.Width = room;
                Widths(row);
                node.In.Add(row);
            }
        }
    }

    private static string TextOf(IReadOnlyList<MenuTextPart> parts, Scope scope, Func<string, string> button)
    {
        string Said(string name) => MenuButtonNames.ActionOf(name) is { } action ? button(action) : scope[name] switch { string s => s, int n => n.ToString(CultureInfo.InvariantCulture), _ => "" };
        if (parts is [var only])
            return only.IsName ? Said(only.Text) : only.Text;
        var text = new StringBuilder();
        foreach (var part in parts)
            text.Append(part.IsName ? Said(part.Text) : part.Text);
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
        return Clamp((node.AskedWidth?.Kind ?? MenuSizeKind.Content) switch
        {
            MenuSizeKind.Pixels => (long)node.AskedWidth!.Value.Value,
            // Neither can be worked out in what goes by its content, which only a menu that's refused asks for.
            MenuSizeKind.Share => asContent ? 0 : Share(node.AskedWidth!.Value.Value, room),
            MenuSizeKind.Fill when !asContent => free,
            _ => ContentWidth(node, Clamp(free, node.MinWidth, node.MaxWidth)),
        }, node.MinWidth, node.MaxWidth);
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
            if (!asContent && Is(child.AskedWidth, MenuSizeKind.Fill))
                fills++;
            // What has a size of its own has it first.
            else if (Is(child.AskedWidth, MenuSizeKind.Pixels) || Is(child.AskedWidth, MenuSizeKind.Share))
                used += Given(child);
        }
        foreach (var child in node.In)
        {
            if (Is(child.AskedWidth, MenuSizeKind.Pixels) || Is(child.AskedWidth, MenuSizeKind.Share))
            {
                set?.Invoke(child, Given(child));
                continue;
            }
            if (!asContent && Is(child.AskedWidth, MenuSizeKind.Fill))
                continue;
            var width = WidthIn(child, Bound(room - used + Across(child.Margin)), asContent);
            used += width;
            set?.Invoke(child, width);
        }
        if (fills > 0)
        {
            var left = Bound(room - used);
            foreach (var child in node.In.Where(c => Is(c.AskedWidth, MenuSizeKind.Fill)))
            {
                var share = (left + fills - 1) / fills--;
                left -= share;
                set!(child, Clamp(share, child.MinWidth, child.MaxWidth));
            }
        }
        return Bound(used);

        int Given(Node child) => WidthIn(child, room, asContent);
    }

    private static void Widths(Node node)
    {
        node.Scrolling?.Measure(node);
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
        if (node.Text is { } text && node.Layout is { } layout)
        {
            node.Run = Print(layout, e, text, room);
            height = Math.Max(height, node.Run.Height);
        }
        var isColumn = IsStack(node, MenuStack.Column);
        long along = node.Scrolling?.Scroller.Total ?? (isColumn ? Gaps(node) : 0);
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
        return Clamp((node.AskedHeight?.Kind ?? MenuSizeKind.Content) switch
        {
            MenuSizeKind.Pixels => (long)node.AskedHeight!.Value.Value,
            MenuSizeKind.Share => asContent ? 0 : Share(node.AskedHeight!.Value.Value, room),
            MenuSizeKind.Fill when !asContent => room - Down(node.Margin),
            _ => ContentHeight(node),
        }, node.MinHeight, node.MaxHeight);
    }

    private static void Heights(Node node)
    {
        ContentHeight(node);
        node.Scrolling?.Show(node);
        var room = Bound(node.Height - Down(node.Padding));
        if (IsStack(node, MenuStack.Column))
        {
            long used = Gaps(node);
            var fills = 0;
            foreach (var child in node.In)
            {
                used += Down(child.Margin);
                if (Is(child.AskedHeight, MenuSizeKind.Fill))
                    fills++;
                else
                    used += child.Height = HeightIn(child, room);
            }
            var left = Bound(room - used);
            foreach (var child in fills == 0 ? [] : node.In.Where(c => Is(c.AskedHeight, MenuSizeKind.Fill)))
            {
                var share = (left + fills - 1) / fills--;
                left -= share;
                child.Height = Clamp(share, child.MinHeight, child.MaxHeight);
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
        if (e.TextAlign == MenuTextAlign.Left || run.Glyphs.Count + run.Insets.Count == 0)
            return run;
        var line = layout.LineHeight();
        var ends = new Dictionary<int, int>();
        foreach (var g in run.Glyphs)
            ends[g.Y / line] = Math.Max(ends.GetValueOrDefault(g.Y / line), g.X + g.Width);
        foreach (var i in run.Insets)
            ends[i.Y / line] = Math.Max(ends.GetValueOrDefault(i.Y / line), i.X + layout.Advance(TextLayout.Inset(i.Inset)));
        return run with
        {
            Glyphs = [.. run.Glyphs.Select(g => g with { X = g.X + Along(g.Y / line) })],
            Insets = [.. run.Insets.Select(i => i with { X = i.X + Along(i.Y / line) })],
        };

        int Along(int at) => (int)Math.Floor((width - ends[at]) * (e.TextAlign == MenuTextAlign.Center ? 0.5 : 1));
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
            if (node.Scrolling is { Scroller: var scroller })
                used = Math.Min(scroller.Total, height);
            pen = isRow ? Part(align.X, width - used) : Part(align.Y, height - used);
            if (node.Scrolling is not null && node.In.Count > 0)
                pen += node.Scrolling.Scroller.TopOf(node.In[0].Row);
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
            child.X = left + x + Off(child.Margin.Left) + Off(child.OffX);
            child.Y = top + y + Off(child.Margin.Top) + Off(child.OffY);
        }
    }

    // ---- What's drawn ------------------------------------------------------------------------------------------------------

    private static void Collect(Node node, float opacity, (ScreenRect Box, MenuClip? Moved)? clip, MenuMover? above, Laid laid)
    {
        opacity *= Math.Clamp(node.Opacity, 0, 1);
        if (node.Changer is { } changer)
        {
            // What it showed is under what it shows now, and gone where that is.
            changer.Join(above, clip?.Moved);
            foreach (var page in opacity > 0 ? changer.Leaving : [])
                laid.Pieces.AddRange(page.Pieces);
            (changer.Cut, changer.PiecesFrom) = (clip?.Moved, laid.Pieces.Count);
            CollectIn(node, opacity, clip, above, laid);
            changer.PiecesTo = laid.Pieces.Count;
        }
        else
            CollectIn(node, opacity, clip, above, laid);
    }

    private static void CollectIn(Node node, float opacity, (ScreenRect Box, MenuClip? Moved)? clip, MenuMover? above, Laid laid)
    {
        var (e, mover) = (node.Element, node.Mover ?? above);
        // Nothing of it is drawn, or can be pointed at.
        if (opacity <= 0)
            return;
        var box = BoxOf(node);
        var inside = new ScreenRect(box.Left + Off(node.Padding.Left), box.Top + Off(node.Padding.Top), box.Right - Off(node.Padding.Right), box.Bottom - Off(node.Padding.Bottom));
        var within = clip;
        if (e.Clip || node.Scrolling is not null)
        {
            // A list's rows go by within its padding.
            var edges = node.Scrolling is null ? box : inside;
            within = (clip is not { Box: var outer } ? edges
                : new ScreenRect(Math.Max(outer.Left, edges.Left), Math.Max(outer.Top, edges.Top), Math.Min(outer.Right, edges.Right), Math.Min(outer.Bottom, edges.Bottom)), clip?.Moved);
            // With nothing that moves there's no working it out again.
            if (laid.Movers.Count > 0)
            {
                within = within.Value with { Moved = new MenuClip(edges, mover, node.Mover is not null, clip?.Moved) };
                laid.Clips.Add(within.Value.Moved!);
            }
        }
        if (node.Part is { } part)
        {
            var map = e.Map is not null ? laid.MapOf(part.Name) : null;
            if (part.Look is { Box: not null } or { Slices: not null } || node.Image is not null || node.Run is { Glyphs.Count: > 0 } or { Insets.Count: > 0 } || map is not null)
            {
                laid.Pieces.Add(new MenuPiece(part.Name, node.Row, box, inside, opacity, part.Look, node.Image, node.Run, part.Font, part.FontScale, node.IsChosen, clip?.Box, within?.Box)
                {
                    Mover = mover, MovesItself = node.Mover is not null, Buttons = node.Buttons, ImageSize = node.Scaled, Cut = clip?.Moved, CutInside = within?.Moved, Map = map,
                });
            }
        }
        if (node.Command is { } command)
            laid.Presses.Add(new MenuPressPlace(node.Part!.Name, command, node.List, node.Row, box, inside, mover, node.Mover is not null, clip?.Box, clip?.Moved));
        if (node.Scrolling is { } scrolling)
        {
            laid.Windows.Add((scrolling.Scroller, within!.Value.Moved!, scrolling.Mover));
            mover = scrolling.Mover;
        }
        if (e.Rows is not null)
            Rows(node, inside, within, mover, laid.Rows);
        foreach (var child in node.In)
            Collect(child, opacity, within, mover, laid);
    }

    /// <summary>Notes where everything is, each after what it's in and what's drawn before it.</summary>
    private static void Note(Node node, bool isSeen, MenuMover? above, List<MenuPlace> places)
    {
        isSeen &= node.Opacity > 0;
        var mover = node.Mover ?? above;
        if (node.Part is { } part)
            places.Add(new MenuPlace(part.Name, node.Row, BoxOf(node), isSeen) { Mover = mover, MovesItself = node.Mover is not null });
        foreach (var child in node.In)
            Note(child, isSeen, node.Scrolling?.Mover ?? mover, places);
    }

    private static ScreenRect BoxOf(Node node) => new(node.X, node.Y, node.X + node.Width, node.Y + node.Height);

    private static void Rows(Node list, ScreenRect inside, (ScreenRect Box, MenuClip? Moved)? clip, MenuMover? mover, List<MenuRowPlace> rows)
    {
        for (var i = 0; i < list.In.Count; i++)
        {
            var row = list.In[i];
            var next = i + 1 < list.In.Count ? list.In[i + 1] : null;
            // What's between two rows is the first's, so that there's nowhere among them that's on neither.
            var place = IsStack(list, MenuStack.Row) ? new ScreenRect(row.X, inside.Top, next?.X ?? row.X + row.Width, inside.Bottom)
                : new ScreenRect(inside.Left, row.Y, inside.Right, next?.Y ?? row.Y + row.Height);
            // Where either may move, it's cut as it's pointed at.
            if (clip is { Box: var c, Moved: null })
                place = new ScreenRect(Math.Max(c.Left, place.Left), Math.Max(c.Top, place.Top), Math.Min(c.Right, place.Right), Math.Min(c.Bottom, place.Bottom));
            if (place.Right > place.Left && place.Bottom > place.Top)
                rows.Add(new MenuRowPlace(list.Part!.Element.Rows!.Bind, row.Row, place) { Mover = mover, Cut = clip?.Moved });
        }
    }
}
