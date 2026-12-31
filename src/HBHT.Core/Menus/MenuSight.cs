using System.Globalization;
using System.Numerics;
using HBHT.Core.Controls;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The sides of an element that a gesture has hold of. None is the whole of it.</summary>
[Flags]
public enum MenuSide
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
}

/// <summary>Which room of an element's is changed by hand.</summary>
public enum MenuRoom
{
    /// <summary>Inside its edges.</summary>
    Padding,
    /// <summary>Outside them.</summary>
    Margin,
    /// <summary>Between what a stack has in it.</summary>
    Gap,
}

/// <summary>A change that would let something be dragged that can't be as it stands.</summary>
/// <param name="Label">What a button for it says.</param>
/// <param name="Tooltip">What it does, in a sentence.</param>
public sealed record MenuOffer(string Label, string Tooltip, MenuTouch Touch);

/// <summary>What can be done to an element by hand, and in words, why the rest can't be (docs/systems/editor.md#editing-a-menu-by-sight).</summary>
/// <param name="Across">Why it can't be moved across, or null where it can.</param>
/// <param name="Down">Why it can't be moved down.</param>
/// <param name="Wide">Why its width can't be dragged.</param>
/// <param name="Tall">Why its height can't be dragged.</param>
/// <param name="Sides">The sides there are to drag: all of them, or for what a stack places, those that move as it grows.</param>
/// <param name="Stack">Which way the stack it's in goes, where a stack places it.</param>
/// <param name="Says">What else there is to know before dragging it, such as that its place goes by a value, or nothing.</param>
/// <param name="Offers">What would let it be dragged as it can't be.</param>
public sealed record MenuGrasp(string? Across, string? Down, string? Wide, string? Tall, MenuSide Sides, MenuStack? Stack, string Says, IReadOnlyList<MenuOffer> Offers)
{
    /// <summary>Whether its place goes by stops, one of which is what's shown, so that that one alone could be moved.</summary>
    public bool IsAtStop { get; init; }

    /// <summary>Why a side or a corner can't be dragged at all, or null where it can one way at least.</summary>
    public string? WhyNot(MenuSide sides)
    {
        var (wide, tall) = ((sides & (MenuSide.Left | MenuSide.Right)) != 0, (sides & (MenuSide.Top | MenuSide.Bottom)) != 0);
        return wide && Wide is null || tall && Tall is null ? null : string.Join(" ", new[] { wide ? Wide : null, tall ? Tall : null }.OfType<string>());
    }
}

/// <summary>
/// A menu as someone changes it by hand: where its elements are, what can be done to each, and what a gesture makes of them. Each gesture goes by the fields the element has already, and lays the menu
/// out again to see what came of it, so it does the same whatever those are.
/// </summary>
/// <param name="beneath">The menu as it is without the mod, whose numbers are gone back to where they do, or null for one of the mod's own.</param>
/// <param name="screen">How large its screen is, in its units.</param>
/// <param name="scrolled">Where its lists that scroll are, or null for at their cursors.</param>
public sealed partial class MenuSight(PluginSet plugins, MenuRecord menu, MenuRecord? beneath, MenuStyleRecord style, IMenuModel model, (int Width, int Height) screen, ButtonPrompts? prompts = null,
    IReadOnlyList<MenuScrolled>? scrolled = null)
{
    private const MenuSide Everywhere = MenuSide.Left | MenuSide.Top | MenuSide.Right | MenuSide.Bottom;

    private IReadOnlyList<MenuPlace>? _places;

    public MenuRecord Menu => menu;

    /// <summary>Where every element is laid out.</summary>
    public IReadOnlyList<MenuPlace> Places => _places ??= Laid(menu);

    // What names mean in the menu, with whether its lists have more than is in sight.
    private MenuScope Scope => field ??= Run(menu) is var run ? MenuLayout.ScopeOf(menu, MenuModels.For(menu, model.Declared), run.Told) with { Scrollers = run.Scrollers, Named = run.Named } : null!;

    /// <summary>How many times it has been laid out, to see where something goes.</summary>
    internal int Layouts { get; private set; }

    private IReadOnlyList<MenuPlace> Laid(MenuRecord of) => Run(of).LaidPlaces;

    private MenuRun Run(MenuRecord of)
    {
        Layouts++;
        var run = new MenuRun(plugins, model, of, style, keepsPlaces: true, prompts);
        run.ScrollTo(scrolled ?? []);
        run.Resize(screen.Width, screen.Height);
        run.Update();
        return run;
    }

    /// <summary>Where an element is: in the row that's asked for, or in the first it's in, or null where it isn't there.</summary>
    public MenuPlace? PlaceOf(string name, int row = -1) => Find(Places, name, row);

    private static MenuPlace? Find(IReadOnlyList<MenuPlace> places, string name, int row)
    {
        MenuPlace? first = null;
        foreach (var place in places)
        {
            if (place.Element != name)
                continue;
            if (place.Row == row)
                return place;
            first ??= place;
        }
        return first;
    }

    private MenuPlace? Seen(string name, int row, MenuElement now) => Find(Laid(One("", name, now).On(menu)), name, row);

    private static MenuTouch One(string what, string name, MenuElement now) => new(what, new Dictionary<string, MenuElement> { [name] = now });

    private MenuElement? Holder(MenuElement e) => e.Parent is { } parent ? menu.Elements.GetValueOrDefault(parent) : null;

    /// <summary>What an element is placed in: what it's in, or where that holds a part, the part's slot.</summary>
    private MenuElement? Around(MenuElement e) => MenuParts.RoomOf(plugins, Holder(e));

    /// <summary>Which way the stack goes that places an element, or null where none does. A list's rows are stacked, and what's in one of them isn't.</summary>
    private MenuStack? StackOf(MenuElement e) => StackIn(Around(e));

    private static MenuStack? StackIn(MenuElement? room) => room is { Stack: { } way, Rows: null } ? way : null;

    /// <summary>What to call what stacks the things in an element: that, or the part it holds.</summary>
    private string StackerOf(string name) => MenuParts.In(plugins, menu.Elements.GetValueOrDefault(name)) is { } part && MenuParts.SlotOf(part) is not null ? $"the part in {name}" : name;

    // ---- What can be done ----------------------------------------------------------------------------------------------------

    /// <summary>What can be done to an element by hand.</summary>
    public MenuGrasp HoldOf(string name, int row = -1)
    {
        if (!_holds.TryGetValue((name, row), out var hold))
            _holds[(name, row)] = hold = HoldFor(name, row);
        return hold;
    }

    private readonly Dictionary<(string, int), MenuGrasp> _holds = [];

    private MenuGrasp HoldFor(string name, int row)
    {
        var e = menu.Elements[name];
        var place = PlaceOf(name, row);
        var (offers, says) = (new List<MenuOffer>(), new List<string>());
        var stack = StackOf(e);
        string? Move(MenuValue<int>? value, string field, bool across)
        {
            if (value is not { Bind: { } bind } its)
                return null;
            if (its.Stops is { Count: > 0 } || its.Each is not null)
            {
                says.Add($"Its {field} goes by {{{bind}}}, and wherever that puts it is moved as far.");
                return null;
            }
            var now = Whole(e, its, row);
            offers.Add(new($"Give it {(across ? "an x" : "a y")} of its own", $"Its {field} is {now} from now on, whatever {{{bind}}} is.", One($"Give {name} {(across ? "an x" : "a y")}", name, across ? e with { X = now } : e with { Y = now })));
            return $"{name}'s {field} is {{{bind}}}, {Whose(bind)}, so it can't be moved {(across ? "sideways" : "up or down")}.";
        }
        var (x, y) = (Move(e.X, "x", true), Move(e.Y, "y", false));
        var (wide, tall) = (Size(true), Size(false));
        if (place is not null && (wide is not null || tall is not null))
            says.Clear();
        if ((e.Shift, e.Orbit) is not (null, null))
            says.Add($"Its {(e.Shift is null ? "orbit" : e.Orbit is null ? "shift" : "shift and its orbit")} {(e.Shift is null || e.Orbit is null ? "has" : "have")} it drawn away from its place. Dragging it moves that place, and it goes as far from there.");
        var sides = stack is null ? Everywhere : SidesIn(Around(e)!.Align ?? default);
        if (stack is not null && OutOf(name, row) is { } outside)
            offers.Add(new($"Take it out of {e.Parent}", outside.Says, outside));
        return new MenuGrasp(x, y, wide, tall, sides, stack, string.Join(" ", says), offers)
        {
            IsAtStop = stack is null && (e.X is { Bind: not null, Stops: not null } across && StopAt(e, across, row) is not null || e.Y is { Bind: not null, Stops: not null } down && StopAt(e, down, row) is not null),
        };

        string? Size(bool across)
        {
            var (value, field, large) = across ? (e.Width, "width", "wide") : (e.Height, "height", "tall");
            string? why = value switch
            {
                { Bind: { } bind, Stops: { Count: > 0 } } its => StopAt(e, its, row) is not null ? null
                    : $"{name}'s {field} goes by {{{bind}}}, and is between two of its stops here. Show it with that at one of them to drag that one.",
                { Bind: { } bind } its => $"{name}'s {field} {(its.Each is null ? "is" : "goes by")} {{{bind}}}, {Whose(bind)}.",
                { Given: { Kind: MenuSizeKind.Pixels or MenuSizeKind.Share } } => null,
                { Given: { Kind: MenuSizeKind.Fill } } => $"{name} fills all the room there is {(across ? "across" : "down")}, so it's as {large} as that. Its margins would hold it in.",
                _ => $"{name} is as {large} as {(e.Rows is null ? "what's in it" : "its rows")}{((across ? e.MaxWidth : e.MaxHeight) is { Given: { } most } ? $", and {most} at the most" : "")}.",
            };
            if (why is null || place is null)
                return why;
            var now = across ? place.Box.Right - place.Box.Left : place.Box.Bottom - place.Box.Top;
            var own = MenuSize.Pixels(now);
            var other = across ? place.Box.Bottom - place.Box.Top : place.Box.Right - place.Box.Left;
            // A picture at a scale of its own is drawn at that only while it's given no size.
            var sized = e.Scale is not null && e.Image is not null && e.Map is null
                ? across ? e with { Scale = null, Width = own, Height = e.Height ?? MenuSize.Pixels(other) } : e with { Scale = null, Height = own, Width = e.Width ?? MenuSize.Pixels(other) }
                : across ? e with { Width = own } : e with { Height = own };
            offers.Add(new($"Give it a {field}", $"Its {field} is {now} from now on, as it is here, and can be dragged.{(value is { Bind: { } was } ? $" It goes by {{{was}}} no longer." : "")}", One($"Give {name} a {field}", name, sized)));
            return why;
        }
    }

    /// <summary>Who says what a value is: the game, or for a part, the menu that holds it.</summary>
    private string Whose(string bind) => menu.Kind == MenuKind.Part && menu.Parameters?.ContainsKey(bind) == true ? "which the menu that holds this part tells it" : "a number of the game's";

    // What's lined up at the far side grows from the near one.
    private static MenuSide SidesIn(Vector2 align) => (align.X >= 1 ? MenuSide.Left : MenuSide.Right) | (align.Y >= 1 ? MenuSide.Top : MenuSide.Bottom);

    /// <summary>What a name stands for where an element is, in one row of the list it's in.</summary>
    private object? ValueOf(MenuElement e, string bind, int row)
    {
        for (var (at, left) = (Holder(e), MenuRecord.MostDeep); at is not null && left > 0; at = Holder(at), left--)
        {
            if (at.Rows is not { } rows || !bind.StartsWith(rows.As + ".", StringComparison.Ordinal))
                continue;
            return Scope.Known.List(rows.Bind) is { } list && model.Rows(list.Name) > Math.Max(row, 0) ? (Scope with { List = list, As = rows.As, Row = Math.Max(row, 0) })[bind] : null;
        }
        return Scope[bind];
    }

    private int Whole(MenuElement e, MenuValue<int> value, int row) =>
        (int)Math.Clamp(MathF.Round(MenuBinding.At(value, MenuBinding.Number(ValueOf(e, value.Bind!, row), value)), MidpointRounding.AwayFromZero), -MenuRecord.Furthest, MenuRecord.Furthest);

    /// <summary>Which of its stops a value that goes by them is at, or past at either end, or null for between two.</summary>
    private int? StopAt<T>(MenuElement e, MenuValue<T> value, int row) where T : struct
    {
        var (at, stops) = (MenuBinding.Number(ValueOf(e, value.Bind!, row), value), value.Stops!);
        if (stops[0].Name is not null)
            return (int)at;
        if (at <= stops[0].At)
            return 0;
        for (var i = 1; i < stops.Count; i++)
        {
            if (at == stops[i].At)
                return i;
        }
        return at > stops[^1].At ? stops.Count - 1 : null;
    }

    // ---- Moving --------------------------------------------------------------------------------------------------------------

    /// <summary>Moves an element so far across and down, by its x and y. One that goes by stops has all of them moved as far, so that it goes on as it did from there.</summary>
    /// <param name="row">Which row of a list it was taken hold of in, or −1.</param>
    /// <param name="onlyStop">Whether only the stop that it's at there moves.</param>
    public MenuTouch Move(string name, int row, int across, int down, bool onlyStop = false)
    {
        var e = menu.Elements[name];
        return One($"Move {name}", name, Moved(e, name, across, down, onlyStop ? row : null));
    }

    private MenuElement Moved(MenuElement e, string name, int across, int down, int? onlyStopIn = null)
    {
        var was = beneath?.Elements.GetValueOrDefault(name);
        return e with { X = Off(e, e.X, was?.X, across, onlyStopIn), Y = Off(e, e.Y, was?.Y, down, onlyStopIn) };
    }

    private MenuValue<int>? Off(MenuElement e, MenuValue<int>? value, MenuValue<int>? was, int by, int? onlyStopIn = null)
    {
        if (by != 0 && value is { Each: not null } counted)
            return counted with { From = Math.Clamp((counted.From?.Value ?? 0) + by, -MenuRecord.Furthest, MenuRecord.Furthest) is var from && from == 0 && was?.From is null ? null : from };
        if (by == 0 || value is { Bind: not null, Stops: null or { Count: 0 } })
            return value;
        if (value is not { Stops: { } stops, Bind: { } bind })
            return OrNone(Math.Clamp((value?.Given ?? 0) + by, -MenuRecord.Furthest, MenuRecord.Furthest), was);
        var only = onlyStopIn is { } row ? StopAt(e, value.Value, row) : null;
        var (least, most) = only is { } one ? (stops[one].Value, stops[one].Value) : (stops.Min(s => s.Value), stops.Max(s => s.Value));
        by = Math.Clamp(by, Math.Min(0, -MenuRecord.Furthest - least), Math.Max(0, MenuRecord.Furthest - most));
        return new(bind, null, [.. stops.Select((s, i) => only is { } at && i != at ? s : s with { Value = s.Value + by })]);
    }

    /// <summary>No offset is none at all, unless that's written beneath.</summary>
    private static MenuValue<int>? OrNone(int value, MenuValue<int>? was) => value == 0 && was is not { Bind: null } ? null : value;

    // ---- Sizing --------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Drags a side or a corner of an element so far, and leaves the sides across from it where they are in what it's in. It keeps to the least and the most it can be. What can't be sized one way
    /// (<see cref="HoldOf"/>) is left as it is that way.
    /// </summary>
    /// <param name="row">Which row of a list it was taken hold of in, or −1.</param>
    public MenuTouch Size(string name, int row, MenuSide sides, int across, int down)
    {
        var (e, was) = (menu.Elements[name], beneath?.Elements.GetValueOrDefault(name));
        if (PlaceOf(name, row) is not { } start)
            return One($"Size {name}", name, e);
        var (hold, now) = (HoldOf(name, row), e);
        if ((sides & (MenuSide.Left | MenuSide.Right)) != 0 && hold.Wide is null)
            now = Along(now, true, (sides & MenuSide.Left) != 0, across);
        if ((sides & (MenuSide.Top | MenuSide.Bottom)) != 0 && hold.Tall is null)
            now = Along(now, false, (sides & MenuSide.Top) != 0, down);
        return One($"Size {name}", name, now);

        MenuElement Along(MenuElement so, bool isAcross, bool isNear, int by)
        {
            var (near, far, room) = Ends(start, isAcross);
            var (size, value, first) = (far - near, isAcross ? so.Width!.Value : so.Height!.Value, isAcross ? was?.Width : was?.Height);
            var wanted = Math.Clamp(size + (isNear ? -by : by), Math.Min(size, 1), MenuRecord.Furthest);
            if (wanted == size)
                return so;
            var made = Try(wanted, out var place);
            var got = Ends(place, isAcross);
            // Held by its least or its most, it's as large as that, and says no more.
            if (got.Far - got.Near != wanted)
            {
                if (got.Far - got.Near == size)
                    return so;
                made = Try(wanted = got.Far - got.Near, out place);
                got = Ends(place, isAcross);
            }
            if (StackOf(e) is not null)
            {
                // Lined up in the middle, a side goes only half as far as it grows.
                var (moved, asked) = (isNear ? got.Near - near : got.Far - far, isNear ? size - wanted : wanted - size);
                if (moved != 0 && Math.Abs(moved) < Math.Abs(asked) && Math.Sign(moved) == Math.Sign(asked))
                    made = Try(Math.Clamp(size + (wanted - size) * asked / moved, 1, MenuRecord.Furthest), out _);
                return made;
            }
            var slid = isNear ? far - room - (got.Far - got.Room) : near - room - (got.Near - got.Room);
            return isAcross ? made with { X = Off(e, made.X, was?.X, slid) } : made with { Y = Off(e, made.Y, was?.Y, slid) };

            MenuElement Try(int large, out MenuPlace seen)
            {
                var its = Sized(e, row, value, first, large, isAcross ? start.Room.Right - start.Room.Left : start.Room.Bottom - start.Room.Top);
                var tried = isAcross ? so with { Width = its } : so with { Height = its };
                seen = Seen(name, row, tried) ?? start;
                return tried;
            }
        }

        static (int Near, int Far, int Room) Ends(MenuPlace p, bool isAcross) => isAcross ? (p.Box.Left, p.Box.Right, p.Room.Left) : (p.Box.Top, p.Box.Bottom, p.Room.Top);
    }

    /// <summary>A size's own way of saying another: in pixels, as a share, or either at the stop it's at.</summary>
    private MenuValue<MenuSize> Sized(MenuElement e, int row, MenuValue<MenuSize> value, MenuValue<MenuSize>? first, int wanted, int room)
    {
        if (value is { Bind: { } bind, Stops: { } stops })
        {
            var at = StopAt(e, value, row) ?? 0;
            var beneath = first is { Stops: { } were } && were.Count == stops.Count ? were[at].Value : (MenuSize?)null;
            return new(bind, null, [.. stops.Select((s, i) => i == at ? s with { Value = Of(s.Value, beneath) } : s)]);
        }
        return Of(value.Given!.Value, first is { Bind: null } given ? given.Given : null);

        MenuSize Of(MenuSize was, MenuSize? beneath) => was.Kind == MenuSizeKind.Share ? MenuSize.Percent(PercentOf(wanted, room, was, beneath)) : MenuSize.Pixels(wanted);
    }

    /// <summary>The share of some room that comes to so many pixels, in as few digits as say it: what it was, or was without the mod, where that does.</summary>
    internal static float PercentOf(int wanted, int room, MenuSize was, MenuSize? beneath)
    {
        foreach (var known in new[] { beneath, was })
        {
            if (known is { Kind: MenuSizeKind.Share, Value: var value } && MenuLayout.Share(value, room) == wanted)
                return value;
        }
        if (room <= 0 || wanted >= room)
            return room <= 0 ? was.Value : 100;
        var exact = 100m * wanted / room;
        for (var digits = 0; digits < 5; digits++)
        {
            foreach (var share in new[] { decimal.Round(exact, digits), decimal.Round(exact, digits) + new decimal(1, 0, 0, false, (byte)digits) })
            {
                if (MenuLayout.Share((float)share, room) == wanted)
                    return (float)share;
            }
        }
        return (float)exact;
    }

    // ---- Room round it and in it ---------------------------------------------------------------------------------------------

    /// <summary>Drags the edge of an element's padding or margin on one side, or the gap of a stack, by so much: more of it for a number over 0. None but a margin goes below 0.</summary>
    /// <param name="side">Which side's, and nothing for a gap.</param>
    public MenuTouch Room(string name, MenuRoom room, MenuSide side, int by)
    {
        var (e, was) = (menu.Elements[name], beneath?.Elements.GetValueOrDefault(name));
        return room switch
        {
            MenuRoom.Gap => One($"Change the gap in {name}", name, e with { Gap = Within(e.Gap, 0) }),
            MenuRoom.Padding => One($"Change the padding of {name}", name, e with { Padding = Sides(e.Padding, was?.Padding, 0) }),
            _ => One($"Change the margin of {name}", name, e with { Margin = Sides(e.Margin, was?.Margin, -MenuRecord.Furthest) }),
        };

        int Within(int now, int least) => Math.Clamp(now + by, Math.Min(now, least), MenuRecord.Furthest);

        MenuSides? Sides(MenuSides? now, MenuSides? first, int least)
        {
            var s = now ?? default;
            s = new MenuSides((side & MenuSide.Left) != 0 ? Within(s.Left, least) : s.Left, (side & MenuSide.Top) != 0 ? Within(s.Top, least) : s.Top,
                (side & MenuSide.Right) != 0 ? Within(s.Right, least) : s.Right, (side & MenuSide.Bottom) != 0 ? Within(s.Bottom, least) : s.Bottom);
            return s == default && first is null ? null : s;
        }
    }

    // ---- The points it's placed by -------------------------------------------------------------------------------------------

    /// <summary>Why the points an element is placed by can't be picked, or null where they can.</summary>
    public string? WhyNoPoints(string name)
    {
        var e = menu.Elements[name];
        return StackOf(e) is not null ? $"{Began(StackerOf(e.Parent!))} is a stack, which places what's in it by its align."
            : HoldOf(name) is var hold && (hold.Across ?? hold.Down) is { } why ? why : null;
    }

    /// <summary>Has an element be placed by another point of what it's in, or by another of its own, and stay where it is on the screen by its x and y.</summary>
    /// <param name="at">The point of what it's in, or null for the one it has.</param>
    /// <param name="pivot">The point of its own, or null for the one it has. One that's the same as <paramref name="at"/> needn't be said.</param>
    public MenuTouch Point(string name, int row, Vector2? at, Vector2? pivot)
    {
        var (e, was) = (menu.Elements[name], beneath?.Elements.GetValueOrDefault(name));
        var to = at ?? e.At ?? default;
        var own = pivot ?? e.Pivot;
        var now = e with
        {
            At = to == default && was?.At is null ? null : to,
            Pivot = own == to && was?.Pivot is null ? null : own,
        };
        if (PlaceOf(name, row) is { } start && Seen(name, row, now) is { } there)
            now = Moved(now, name, start.Box.Left - there.Box.Left, start.Box.Top - there.Box.Top);
        return One(at is not null ? $"Place {name} from the {WordsOf(to)}" : $"Place {name} by its {WordsOf(own ?? to)}", name, now);
    }

    /// <summary>Has a stack line what's in it up elsewhere.</summary>
    public MenuTouch Align(string name, Vector2 to) =>
        One($"Line up what's in {name}", name, menu.Elements[name] with { Align = to == default && beneath?.Elements.GetValueOrDefault(name)?.Align is null ? null : to });

    /// <summary>Some words as a sentence begins, but for an element's name, which is as it's written.</summary>
    private static string Began(string words) => words.StartsWith("the ", StringComparison.Ordinal) ? "T" + words[1..] : words;

    /// <summary>One of the nine points, in words: "top left", "middle", "bottom".</summary>
    public static string WordsOf(Vector2 point)
    {
        var (across, down) = (point.X switch { 0 => "left", 0.5f => "", 1 => "right", _ => null }, point.Y switch { 0 => "top", 0.5f => "", 1 => "bottom", _ => null });
        return across is null || down is null ? string.Create(CultureInfo.InvariantCulture, $"point {point.X}, {point.Y}") : (down + " " + across).Trim() is { Length: > 0 } words ? words : "middle";
    }
}
