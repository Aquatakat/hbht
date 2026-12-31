using System.Numerics;
using System.Text.Json;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>Where a line is that something was brought to: an edge or the middle of what it's in, or of what's beside it.</summary>
/// <param name="IsDown">Whether it goes down the screen, at so far across, rather than across it.</param>
public readonly record struct MenuGuide(bool IsDown, float At, int From, int To);

/// <summary>What bringing something to the lines near it comes to: how much further it goes for that, and the lines.</summary>
public readonly record struct MenuSnap(int Across, int Down, IReadOnlyList<MenuGuide> Guides);

/// <summary>A place among what's in a stack.</summary>
/// <param name="Before">Which of the elements in the stack it's before, counted without the one that's going there.</param>
/// <param name="Line">Where it is, as a line or as thin a box as there's room for.</param>
/// <param name="IsHere">Whether it's where the element is already.</param>
public readonly record struct MenuSlot(int Before, ScreenRect Line, bool IsHere);

/// <summary>What putting an element somewhere among the others would come to.</summary>
/// <param name="Touch">What it does, or null where it can't go there.</param>
/// <param name="Says">What comes of its place by that, or why it can't go there.</param>
public sealed record MenuPut(MenuTouch? Touch, string Says);

public sealed partial class MenuSight
{
    // ---- Lines to go by --------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Brings a box that's being dragged to the edges and middles of what it's in and of what's beside it, where it's near one. A middle that's at half a unit is met to the left and above, as the layout has it.
    /// </summary>
    /// <param name="box">Where it would be.</param>
    /// <param name="sides">The sides that are being dragged, or none for all of it.</param>
    /// <param name="near">How near is near, in units.</param>
    public MenuSnap Snap(string name, int row, ScreenRect box, MenuSide sides, float near)
    {
        if (PlaceOf(name, row) is not { } start)
            return new(0, 0, []);
        List<ScreenRect> others = [start.Room, .. Places.Where(p => p.Row == start.Row && p.Element != name && menu.Elements.TryGetValue(p.Element, out var e) && e.Parent == menu.Elements[name].Parent).Select(p => p.Box)];
        var guides = new List<MenuGuide>();
        var across = One(true);
        var down = One(false);
        // The lines go as far as what they're between, once both are known.
        box = new ScreenRect(box.Left + across, box.Top + down, box.Right + across, box.Bottom + down);
        Add(true);
        Add(false);
        return new(across, down, guides);

        int One(bool isAcross)
        {
            int? best = null;
            foreach (var mine in Mine(isAcross))
            {
                foreach (var other in others)
                {
                    foreach (var line in Lines(other, isAcross))
                    {
                        var by = (int)MathF.Floor(line - mine);
                        if (MathF.Abs(line - mine) <= near && (best is not { } b || Math.Abs(by) < Math.Abs(b)))
                            best = by;
                    }
                }
            }
            return best ?? 0;
        }

        void Add(bool isAcross)
        {
            foreach (var line in others.SelectMany(o => Lines(o, isAcross)).Distinct())
            {
                if (!Mine(isAcross).Any(m => line - m is >= 0 and < 1))
                    continue;
                var on = others.Where(o => Lines(o, isAcross).Contains(line)).Append(box).ToList();
                guides.Add(isAcross ? new(true, line, on.Min(o => o.Top), on.Max(o => o.Bottom)) : new(false, line, on.Min(o => o.Left), on.Max(o => o.Right)));
            }
        }

        float[] Mine(bool isAcross)
        {
            var (nearSide, farSide) = isAcross ? (MenuSide.Left, MenuSide.Right) : (MenuSide.Top, MenuSide.Bottom);
            var lines = Lines(box, isAcross);
            return sides == MenuSide.None ? lines : (sides & nearSide) != 0 ? [lines[0]] : (sides & farSide) != 0 ? [lines[2]] : [];
        }

        static float[] Lines(ScreenRect r, bool isAcross) => isAcross ? [r.Left, (r.Left + r.Right) / 2f, r.Right] : [r.Top, (r.Top + r.Bottom) / 2f, r.Bottom];
    }

    // ---- Among the others ------------------------------------------------------------------------------------------------------

    /// <summary>What's in an element, or on the screen itself for null, in the order it's drawn and stacked in.</summary>
    public IReadOnlyList<string> In(string? parent) => [.. MenuOutline.InOrder(menu.Elements.Where(e => e.Value.Parent == parent)).Select(e => e.Key)];

    /// <summary>Where in its stack an element would go, let go of at a point. Null for one that's in none, or isn't there.</summary>
    public MenuSlot? SlotAt(string name, int row, float x, float y)
    {
        var e = menu.Elements[name];
        if (StackOf(e) is not { } way || PlaceOf(name, row) is not { } start)
            return null;
        var isAcross = way == MenuStack.Row;
        var all = In(e.Parent).Where(n => n != name).ToList();
        var seen = all.Select(n => Places.FirstOrDefault(p => p.Element == n && p.Row == start.Row)).OfType<MenuPlace>().ToList();
        var at = isAcross ? x : y;
        var before = seen.TakeWhile(p => at >= (isAcross ? p.Box.Left + p.Box.Right : p.Box.Top + p.Box.Bottom) / 2f).Count();
        var own = seen.TakeWhile(p => (isAcross ? p.Box.Left : p.Box.Top) < (isAcross ? start.Box.Left : start.Box.Top) || Comes(p.Element, name)).Count();
        var (room, last) = (start.Room, before > 0 ? seen[before - 1].Box : (ScreenRect?)null);
        var next = before < seen.Count ? seen[before].Box : (ScreenRect?)null;
        var line = (last, next) switch
        {
            ({ } l, { } n) => isAcross ? (l.Right + n.Left) / 2 : (l.Bottom + n.Top) / 2,
            ({ } l, null) => isAcross ? l.Right : l.Bottom,
            (null, { } n) => isAcross ? n.Left : n.Top,
            _ => isAcross ? start.Box.Left : start.Box.Top,
        };
        return new(before < seen.Count ? all.IndexOf(seen[before].Element) : seen.Count > 0 ? all.IndexOf(seen[^1].Element) + 1 : all.Count,
            isAcross ? new ScreenRect(line, room.Top, line, room.Bottom) : new ScreenRect(room.Left, line, room.Right, line), before == own);

        bool Comes(string one, string other) => MenuOutline.InOrder([KeyValuePair.Create(one, menu.Elements[one]), KeyValuePair.Create(other, e)]).First().Key == one;
    }

    /// <summary>Takes an element out of its stack and leaves it where it is, in the nearest of what that's in that isn't a stack. Null for one that isn't in a stack.</summary>
    private MenuTouch? OutOf(string name, int row)
    {
        var inside = menu.Elements[name].Parent;
        for (var left = MenuRecord.MostDeep; inside is not null && left > 0; left--)
        {
            var parent = menu.Elements.GetValueOrDefault(inside)?.Parent;
            if (parent is null || !menu.Elements.TryGetValue(parent, out var holder))
                return null;
            if (StackIn(MenuParts.RoomOf(plugins, holder)) is null)
                return Put(name, row, parent, In(parent).ToList().IndexOf(inside) + 1).Touch;
            inside = parent;
        }
        return null;
    }

    /// <summary>
    /// Puts an element in another, or elsewhere among those it's with. In a stack it takes its turn, and anywhere else it stays where it is on the screen.
    /// </summary>
    /// <param name="row">Which row of a list it was taken hold of in, or −1.</param>
    /// <param name="parent">What it's to be in, or null for the screen itself.</param>
    /// <param name="before">Which of what's in there it's to be before, counted without itself: as many as there are for the last.</param>
    public MenuPut Put(string name, int row, string? parent, int before)
    {
        var e = menu.Elements[name];
        var others = In(parent).Where(n => n != name).ToList();
        before = Math.Clamp(before, 0, others.Count);
        var isSame = e.Parent == parent;
        if (!isSame && WhyNotIn(name, parent) is { } why)
            return new(null, why);
        var elements = Ordered(name, parent, others, before);
        var now = elements.GetValueOrDefault(name, e) with { Parent = parent };
        // What it's really in, which for one that holds a part is the part's slot.
        var holder = parent is null ? null : MenuParts.RoomOf(plugins, menu.Elements[parent]);
        var way = StackIn(holder);
        var among = before == 0 ? others.Count == 0 ? "" : $", before {others[0]}" : $", after {others[before - 1]}";
        if (isSame)
        {
            elements[name] = now;
            return new(new MenuTouch($"Move {name}{among.Replace(",", "", StringComparison.Ordinal)}", elements), way is null
                ? $"{name} goes{(among.Length == 0 ? " where it is" : among[1..])}: it's drawn {(before == 0 ? "before the rest, under them" : "over that")}, and stays where it is."
                : $"{name} goes{(among.Length == 0 ? " where it is" : among[1..])}.");
        }

        var says = new List<string> { parent is null ? $"{name} goes in nothing else{among}." : StackerOf(parent) is var into && into == parent ? $"{name} goes in {parent}{among}." : $"{name} goes in the slot of {into}{among}." };
        var start = PlaceOf(name, row);
        if (way is { } its)
        {
            now = now with { At = null, Pivot = null, X = Kept(e.X), Y = Kept(e.Y) };
            says.Add($"{Began(StackerOf(parent!))} puts what's in it {(its == MenuStack.Row ? "side by side" : "one under another")}, so it takes its turn there{(StackOf(e) is null && (e.At, e.Pivot, e.X, e.Y) != default ? ", and the place it had is let go of" : "")}.");
        }
        now = Settled(now, true);
        now = Settled(now, false);
        elements[name] = now;
        var touch = new MenuTouch(parent is null ? $"Take {name} out of {e.Parent}" : $"Put {name} in {parent}", elements);
        var there = Find(Laid(touch.On(menu)), name, row);
        if (way is null && (start is null || there is null))
            says.Add($"It isn't there in what's shown, so its place is by the same numbers as before{(parent is null ? "" : $", in {parent}")}.");
        else if (way is null)
        {
            now = Moved(now, name, start!.Box.Left - there!.Box.Left, start.Box.Top - there.Box.Top);
            elements[name] = now;
            says.Add(holder?.Rows is not null ? $"It stays where it is in the first row, and is there in each of {parent}'s." : "It stays where it is on the screen.");
        }
        if (start is not null && there is not null && (Large(start), Large(there)) is var (was, will) && was != will)
            says.Add($"It's {will.Width} × {will.Height} there, and was {was.Width} × {was.Height}.");
        if (Lost(name, parent) is { Length: > 0 } lost)
            says.Add(lost);
        return new(touch with { Says = string.Join(" ", says) }, string.Join(" ", says));

        // One that goes by a value goes on doing so.
        static MenuValue<int>? Kept(MenuValue<int>? value) => value is { Bind: not null } ? value : null;

        static (int Width, int Height) Large(MenuPlace p) => (p.Box.Right - p.Box.Left, p.Box.Bottom - p.Box.Top);

        // A share of what's as large as what's in it, or all of that, can't be worked out.
        MenuElement Settled(MenuElement of, bool isAcross)
        {
            var size = isAcross ? of.Width : of.Height;
            var kind = KindOf(size);
            var isAlong = way == (isAcross ? MenuStack.Row : MenuStack.Column);
            if (start is null || kind is not (MenuSizeKind.Share or MenuSizeKind.Fill) || holder is null || HasRoom(holder, isAcross) || kind == MenuSizeKind.Fill && isAlong)
                return of;
            var large = isAcross ? start.Box.Right - start.Box.Left : start.Box.Bottom - start.Box.Top;
            says.Add($"{Began(StackerOf(parent!))} is as {(isAcross ? "wide" : "tall")} as what's in it, so {name}'s {(isAcross ? "width" : "height")} is {large} from now on, and not {(kind == MenuSizeKind.Fill ? "all there is" : "a share")}.");
            return isAcross ? of with { Width = MenuSize.Pixels(large) } : of with { Height = MenuSize.Pixels(large) };
        }
    }

    private static MenuSizeKind KindOf(MenuValue<MenuSize>? size) =>
        (size is not { } its ? null : its.Bind is null ? its.Given?.Kind : its.Stops is [var first, ..] ? first.Value.Kind : MenuSizeKind.Pixels) ?? MenuSizeKind.Content;

    /// <summary>Whether what's in an element has room of a size that's known one way before it's looked at, which a list's row has only across the list.</summary>
    private static bool HasRoom(MenuElement holder, bool isAcross) => (holder.Rows is null || holder.Stack == (isAcross ? MenuStack.Column : MenuStack.Row))
        && KindOf(isAcross ? holder.Width : holder.Height) != MenuSizeKind.Content;

    /// <summary>Why an element can't go in another, or null where it can.</summary>
    private string? WhyNotIn(string name, string? parent)
    {
        if (menu.Styles?.Values.Any(s => s?.Root == name) == true)
            return $"{name} is what the menu shows, with all that's in it, so it's on the screen itself.";
        // A part that's in no style shows all of its elements.
        if (parent is null && menu.Kind == MenuKind.Part && menu.Styles is not { Count: > 0 })
            return null;
        if (parent is null)
            return $"Only what a style names as its root is shown on the screen itself, so {name} would be nowhere. Put it in one of the others.";
        if (!menu.Elements.ContainsKey(parent))
            return $"There's no {parent}.";
        if (MenuParts.In(plugins, menu.Elements[parent]) is { } part && MenuParts.SlotOf(part) is null)
            return $"{parent} holds the part {part.Label ?? part.Id.ToString()}, which has no slot for anything to go in. Put {name} beside {parent}.";
        var above = 0;
        for (var at = parent; at is not null; at = menu.Elements.GetValueOrDefault(at)?.Parent)
        {
            if (at == name)
                return parent == name ? $"{name} can't be in itself." : $"{parent} is in {name}, so {name} can't go in it.";
            if (++above > MenuRecord.MostDeep)
                break;
        }
        var inside = Inside(name);
        if (above + inside.Max(i => i.Deep) + 1 > MenuRecord.MostDeep)
            return $"That's too deep: {MenuRecord.MostDeep} in one another is the most.";
        if (ListAt(parent) is { } list)
        {
            if (inside.FirstOrDefault(i => menu.Elements[i.Name].Rows is not null).Name is { } other)
                return $"{list} draws a row for each of a list, and {other} is a list too, which can't be in another's row.";
            if (inside.FirstOrDefault(i => menu.Elements[i.Name].Map is not null).Name is { } map)
                return $"{list} draws a row for each of a list, and there's one minimap, which is {map}'s.";
            if (inside.FirstOrDefault(i => menu.Elements[i.Name].Scene is not null).Name is { } scene)
                return $"{list} draws a row for each of a list, and {scene} shows a 3D scene, which can't be in one.";
            if (inside.FirstOrDefault(i => menu.Elements[i.Name].Screen is not null).Name is { } shown)
                return $"{list} draws a row for each of a list, and {shown} shows one of the game's screens, which there's one of.";
        }
        return null;
    }

    /// <summary>An element and all that's in it.</summary>
    internal IReadOnlySet<string> Within(string name) => Inside(name).Select(i => i.Name).ToHashSet(StringComparer.Ordinal);

    /// <summary>An element and all that's in it, with how deep each is in it.</summary>
    private List<(string Name, int Deep)> Inside(string name)
    {
        var all = new List<(string Name, int Deep)> { (name, 0) };
        for (var i = 0; i < all.Count; i++)
        {
            var (of, deep) = all[i];
            all.AddRange(menu.Elements.Where(e => e.Value.Parent == of && all.All(a => a.Name != e.Key)).Select(e => (e.Key, deep + 1)));
        }
        return all;
    }

    /// <summary>The element whose rows something in another is drawn in, or null for none.</summary>
    private string? ListAt(string? parent)
    {
        for (var (at, left) = (parent, MenuRecord.MostDeep); at is not null && left > 0 && menu.Elements.TryGetValue(at, out var e); at = e.Parent, left--)
        {
            if (e.Rows is not null)
                return at;
        }
        return null;
    }

    /// <summary>What an element names that means nothing in another place, as a row's values don't outside its list, in words.</summary>
    private string Lost(string name, string? parent)
    {
        if (ListAt(menu.Elements[name].Parent) is not { } list || ListAt(parent) == list)
            return "";
        var row = menu.Elements[list].Rows!.As + ".";
        var names = Inside(name).Where(i => JsonSerializer.Serialize(menu.Elements[i.Name], PluginJson.Options) is var said
            && (said.Contains('"' + row, StringComparison.Ordinal) || said.Contains('{' + row, StringComparison.Ordinal))).Select(i => i.Name).ToList();
        return names.Count == 0 ? "" : $"{string.Join(" and ", names)} {(names.Count == 1 ? "goes" : "go")} by what a row of {list}'s has, which there's none of there, so give {(names.Count == 1 ? "it" : "them")} something else.";
    }

    /// <summary>The orders that put an element before one of the others, changing as few as can be: those there are beneath the mod where they come to the same.</summary>
    private Dictionary<string, MenuElement> Ordered(string name, string? parent, List<string> others, int before)
    {
        var e = menu.Elements[name];
        var made = new Dictionary<string, MenuElement>(StringComparer.Ordinal);
        List<string> wanted = [.. others[..before], name, .. others[before..]];
        if (beneath is not null && wanted.All(n => beneath.Elements.TryGetValue(n, out var was) && was.Parent == parent)
            && wanted.SequenceEqual(MenuOutline.InOrder(wanted.Select(n => KeyValuePair.Create(n, beneath.Elements[n]))).Select(n => n.Key)))
        {
            foreach (var n in wanted.Where(n => menu.Elements[n].Order != beneath.Elements[n].Order))
                made[n] = menu.Elements[n] with { Order = beneath.Elements[n].Order };
            return made;
        }
        var last = before > 0 ? Key(others[before - 1]) : ((int, string)?)null;
        var next = before < others.Count ? Key(others[before]) : ((int, string)?)null;
        foreach (var order in new[] { e.Order, last?.Item1, next?.Item1, last?.Item1 + 1, next?.Item1 - 1, 0 }.OfType<int>())
        {
            if ((last is not { } l || Less(l, (order, name))) && (next is not { } n || Less((order, name), n)))
            {
                if (order != e.Order)
                    made[name] = e with { Order = order };
                return made;
            }
        }
        // There's no room between the two, so those after it go on, or those before it go back, whichever are fewer.
        var (after, first) = (Shift(others[before..], 1), Shift(((IEnumerable<string>)others[..before]).Reverse(), -1));
        foreach (var (n, order) in after.Count <= first.Count ? after : first)
            made[n] = menu.Elements[n] with { Order = order };
        return made;

        (int Order, string Name) Key(string n) => (menu.Elements[n].Order, n);

        List<(string Name, int Order)> Shift(IEnumerable<string> pushed, int way)
        {
            // The element is beside the one on its other side, and each after that beside the one before.
            var at = way > 0 ? Beside(last!.Value, name, 1) : Beside(next!.Value, name, -1);
            var moved = new List<(string, int)>();
            if (at.Order != e.Order)
                moved.Add((name, at.Order));
            foreach (var n in pushed)
            {
                var key = Key(n);
                if (way > 0 ? Less(at, key) : Less(key, at))
                    break;
                at = Beside(at, n, way);
                moved.Add((n, at.Order));
            }
            return moved;
        }

        static (int Order, string Name) Beside((int Order, string Name) one, string n, int way) =>
            ((way > 0 ? string.CompareOrdinal(n, one.Name) > 0 : string.CompareOrdinal(n, one.Name) < 0) ? one.Order : one.Order + way, n);

        static bool Less((int Order, string Name) a, (int Order, string Name) b) => a.Order < b.Order || a.Order == b.Order && string.CompareOrdinal(a.Name, b.Name) < 0;
    }
}
