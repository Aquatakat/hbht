using System.Globalization;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The handles on the element that's picked, and what the mouse and the arrows do with them (docs/systems/editor.md#editing-a-menu-by-sight). What a gesture comes to is <see cref="MenuDrag"/>'s: until it's let go of the preview
/// shows the menu as it would be, and then <see cref="Done"/> has the one change to make.
/// </summary>
internal sealed class MenuHandles(MenuPreview preview)
{
    // How far the pointer goes before something pressed is dragged, how near a handle or an edge it takes hold of it, how near what's dragged is brought to a line, how large a handle is and how small what has them can look.
    private const float Holds = 4, Reach = 7, Near = 6, Handle = 7, Least = 28, Edge = 3;

    private static readonly Color Line = new(0.55f, 0.85f, 1), Under = new(0, 0, 0, 0.75f), Guide = new(1, 0.45f, 0.75f),
        OfPadding = new(0.45f, 0.9f, 0.5f), OfMargin = new(1, 0.65f, 0.3f), OfGap = new(0.8f, 0.55f, 1);

    private static readonly MenuSide[] Corners = [MenuSide.Left | MenuSide.Top, MenuSide.Right | MenuSide.Top, MenuSide.Left | MenuSide.Bottom, MenuSide.Right | MenuSide.Bottom],
        Edges = [MenuSide.Left, MenuSide.Top, MenuSide.Right, MenuSide.Bottom];

    private MenuSight? _sight;
    private MenuRecord? _of;
    private MenuDrag? _drag;
    private (Vector2 At, MenuGrip? Grip)? _pressed;
    private Vector2 _pointer;
    // Where the menu's lists were as something was taken hold of, by the row that it's in, which stays there whatever becomes of its size.
    private IReadOnlyList<MenuScrolled> _scrolled = [];
    // How far the arrows have moved it since the first of them was pressed.
    private Vector2I _nudged;
    private MenuTouch? _nudge;

    /// <summary>The menu as it is without the mod, for one the mod can change, or null.</summary>
    public MenuRecord? Beneath { get; set; }

    /// <summary>Why nothing of it can be changed, or null where it can.</summary>
    public string? WhyNot { get; set; }

    /// <summary>Which row of a list the picked element was taken hold of in, or −1.</summary>
    public int Row { get; set; } = -1;

    /// <summary>Why what's picked can't be changed here, as it's in a part that this menu holds, or null for one of its own.</summary>
    public string? Inside { get; set; }

    /// <summary>Whether what's dragged is brought to the lines near it, unless Alt is held.</summary>
    public bool Snaps { get; set; } = true;

    /// <summary>Whether the handles are those of its padding, its margin and its gap.</summary>
    public bool IsOfRoom { get; set; }

    /// <summary>Whether what's in a stack is moved off its place there, rather than to another turn.</summary>
    public bool IsOffPlace { get; set; }

    /// <summary>Whether of a place that goes by stops, only the one it's at moves.</summary>
    public bool OnlyStop { get; set; }

    /// <summary>Something was let go of, or the arrows were: the change to make.</summary>
    public event Action<MenuTouch>? Done;

    /// <summary>What there is to say of what's held, or of what can't be, or null for no more of that.</summary>
    public event Action<string?>? Told;

    private string? Picked => preview.Picked;

    public bool IsBusy => _drag is not null || _nudge is not null;

    /// <summary>What's shown, to change it from.</summary>
    public MenuSight? Sight => _sight ??= Fresh();

    /// <summary>What can be done to the picked element, or null where it isn't there.</summary>
    public MenuGrasp? Hold => Picked is { } name && Sight is { } sight && sight.Menu.Elements.ContainsKey(name) && sight.PlaceOf(name, Row) is not null ? sight.HoldOf(name, Row) : null;

    private MenuSight? Fresh()
    {
        var sight = preview.See(Beneath);
        _of = sight?.Menu;
        return sight;
    }

    /// <summary>Has all that moves by itself or was on its way somewhere be still, and the menu as it is then to be changed from.</summary>
    private void Still()
    {
        preview.IsStill = true;
        _scrolled = preview.ScrolledTo(Row);
        _sight = preview.See(Beneath, _scrolled);
        _of = _sight?.Menu;
        if (_of is not { } menu)
            return;
        // Which is forgotten as the menu's shown again.
        var sight = _sight;
        preview.Try(menu, _scrolled);
        _sight = sight;
    }

    /// <summary>The menu, what's in it or where it all is has changed. What's held is let go of with nothing done.</summary>
    public void Forget()
    {
        if (_drag is not null || _nudge is not null)
            return;
        _sight = null;
    }

    /// <summary>Lets go of what's held, with nothing done, as Escape does.</summary>
    public void Stop()
    {
        var wasBusy = IsBusy;
        (_drag, _nudge, _nudged, _pressed) = (null, null, default, null);
        preview.IsStill = false;
        if (wasBusy)
            Told?.Invoke(null);
        if (wasBusy && _of is { } was)
            preview.Try(was, _scrolled);
        _sight = null;
        preview.Redraw();
    }

    // ---- The mouse and the arrows --------------------------------------------------------------------------------------------

    /// <summary>Whether an event on the preview was for this.</summary>
    public bool Takes(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                if (button.Pressed)
                    Press(button.Position);
                else
                    LetGo(button.Position);
                return true;
            case InputEventMouseMotion motion:
                return Move(motion);
            case InputEventKey { Keycode: Key.Alt, Echo: false } when _drag is not null:
                Drag(_pointer, ((InputEventKey)e).Pressed);
                return true;
            case InputEventKey { Pressed: true, Keycode: Key.Escape } when IsBusy || _pressed is not null:
                Stop();
                return true;
            case InputEventKey { AltPressed: false, CtrlPressed: false } key when WayOf(key.Keycode) is { } way:
                if (key.Pressed)
                    Nudge(way * (key.ShiftPressed ? 10 : 1));
                else
                    EndNudge();
                return true;
            default:
                return false;
        }
    }

    private static Vector2I? WayOf(Key key) => key switch { Key.Left => new(-1, 0), Key.Right => new(1, 0), Key.Up => new(0, -1), Key.Down => new(0, 1), _ => null };

    private void Press(Vector2 at)
    {
        EndNudge();
        preview.TakeKeys();
        _pointer = at;
        _pressed = (at, preview.CanPick ? GripAt(at) : null);
        // What's about to be dragged doesn't go off from under the pointer.
        if (_pressed is { Grip: not null } && WhyNot is null)
            preview.IsStill = true;
    }

    private bool Move(InputEventMouseMotion motion)
    {
        _pointer = motion.Position;
        if (_drag is not null)
        {
            Drag(motion.Position, motion.AltPressed);
            return true;
        }
        if (_pressed is not { } pressed)
        {
            preview.Pointer = preview.CanPick ? CursorOf(GripAt(motion.Position)) : Control.CursorShape.Arrow;
            return false;
        }
        if (pressed.At.DistanceTo(motion.Position) <= Holds)
            return true;
        if (pressed.Grip is null && Inside is { } inside && Frame?.HasPoint(pressed.At) == true)
        {
            Refuse(inside);
            return true;
        }
        if (pressed.Grip is not { } grip)
        {
            // Where there's nothing to take hold of, it's the menu that's dragged about.
            preview.Pan(motion.Relative);
            return true;
        }
        Begin(grip, pressed.At);
        if (_drag is not null)
            Drag(motion.Position, motion.AltPressed);
        return true;
    }

    /// <summary>Takes hold, or says why that can't be.</summary>
    private void Begin(MenuGrip grip, Vector2 at)
    {
        if (WhyNot is { } why)
        {
            Refuse(why);
            return;
        }
        _sight = Fresh();
        if (Hold is not { } hold)
        {
            Refuse(null);
            return;
        }
        if (grip.Kind == MenuGripKind.Side && hold.WhyNot(grip.Sides) is { } still)
        {
            Refuse(still);
            return;
        }
        if (grip.Kind == MenuGripKind.Move && hold is { Across: { } across, Down: { } down })
        {
            Refuse($"{across} {down}");
            return;
        }
        // Where it was as it was pressed, wherever settling it has it go.
        var from = preview.On(at);
        Still();
        if (_sight is not { } sight)
            return;
        _drag = new MenuDrag(sight, Picked!, Row, grip, from.X, from.Y, OnlyStop);
        // One way only is worth a word.
        Told?.Invoke(grip.Kind == MenuGripKind.Move ? hold.Across ?? hold.Down ?? (hold.Says.Length > 0 ? hold.Says : null) : null);
    }

    private void Refuse(string? why)
    {
        _pressed = null;
        preview.IsStill = false;
        Told?.Invoke(why);
    }

    private void Drag(Vector2 at, bool isFree)
    {
        var on = preview.On(at);
        if (!_drag!.To(on.X, on.Y, Snaps && !isFree, Near / preview.PixelsAUnit, Place?.Carried ?? default))
            return;
        preview.Try(_drag.Touch.On(_sight!.Menu), _scrolled);
        if (_drag.Grip.Kind == MenuGripKind.Turn)
            Told?.Invoke(_drag.Says);
    }

    private void LetGo(Vector2 at)
    {
        if (_drag is { } drag)
        {
            _pressed = null;
            if (!drag.IsChange)
            {
                Stop();
                return;
            }
            _drag = null;
            preview.IsStill = false;
            Finish(drag.Touch);
            return;
        }
        var wasPressed = _pressed is { } pressed && pressed.At.DistanceTo(at) <= Holds;
        _pressed = null;
        preview.IsStill = false;
        if (wasPressed && preview.CanPick)
            preview.Click(at);
    }

    private void Finish(MenuTouch touch)
    {
        var was = _of;
        _sight = null;
        Told?.Invoke(null);
        Done?.Invoke(touch);
        // One that was refused, or came to nothing, is as it was.
        if (preview.See(Beneath)?.Menu == was && was is not null)
            preview.Try(was, _scrolled);
        preview.Redraw();
    }

    private void Nudge(Vector2I by)
    {
        if (Picked is not { } name || _drag is not null)
            return;
        if (WhyNot is { } why)
        {
            Told?.Invoke(why);
            return;
        }
        if (Inside is { } inside)
        {
            Told?.Invoke(inside);
            return;
        }
        if (_nudge is null)
            _sight = Fresh();
        if (Hold is not { } hold || _sight is not { } sight)
            return;
        if (hold.Stack is { } stack && !IsOffPlace)
        {
            var turn = stack == MenuStack.Row ? by.X : by.Y;
            var (parent, all) = (sight.Menu.Elements[name].Parent, sight.In(sight.Menu.Elements[name].Parent).ToList());
            var to = all.IndexOf(name) + Math.Sign(turn);
            if (turn == 0)
                Told?.Invoke($"{name} takes its turn in {parent}, {(stack == MenuStack.Row ? "from left to right" : "from top to bottom")}. Turn on Off its place to move it from there.");
            else if (to >= 0 && to < all.Count && sight.Put(name, Row, parent, to) is { Touch: { } turned })
                Finish(turned);
            return;
        }
        if ((by.X != 0 ? hold.Across : hold.Down) is { } still)
        {
            Told?.Invoke(still);
            return;
        }
        if (_nudge is null)
        {
            Still();
            sight = _sight!;
        }
        _nudged += by;
        _nudge = sight.Move(name, Row, _nudged.X, _nudged.Y, OnlyStop);
        preview.Try(_nudge.On(sight.Menu), _scrolled);
        Told?.Invoke(MenuDrag.Way(_nudged.X, _nudged.Y));
    }

    private void EndNudge()
    {
        if (_nudge is not { } touch || _sight is not { } sight)
            return;
        if (!touch.IsChange(sight.Menu))
        {
            Stop();
            return;
        }
        (_nudge, _nudged) = (null, default);
        preview.IsStill = false;
        Finish(touch);
    }

    /// <summary>The keys have gone elsewhere, so an arrow that's down isn't heard being let go of.</summary>
    public void LeaveKeys() => EndNudge();

    // ---- What's where ----------------------------------------------------------------------------------------------------------

    private Rect2 RectOf(ScreenRect box)
    {
        var from = preview.Here(new Vector2(box.Left, box.Top));
        return new Rect2(from, preview.Here(new Vector2(box.Right, box.Bottom)) - from);
    }

    private MenuPlace? Place
    {
        get
        {
            MenuPlace? first = null;
            foreach (var place in preview.Places)
            {
                if (place.Element != Picked)
                    continue;
                if (place.Row == Row)
                    return place;
                first ??= place;
            }
            return first;
        }
    }

    /// <summary>What the handles are round: the element, or more than it where that's too small to have them apart.</summary>
    private Rect2? Frame => Place is { } place ? RectOf(place.Box) is var r ? new Rect2(r.Position - Missing(r), r.Size + 2 * Missing(r)) : null : null;

    private static Vector2 Missing(Rect2 r) => ((new Vector2(Least, Least) - r.Size) / 2).Max(Vector2.Zero);

    // In sight, for one at the very edge of the screen.
    private Vector2 InSight(Vector2 at) => preview.Nearness > 1 ? at : at.Clamp(new(Handle / 2, Handle / 2), preview.Size - new Vector2(Handle / 2, Handle / 2));

    private static Vector2 AtSides(Rect2 r, MenuSide sides) => new(
        (sides & MenuSide.Left) != 0 ? r.Position.X : (sides & MenuSide.Right) != 0 ? r.End.X : r.GetCenter().X, (sides & MenuSide.Top) != 0 ? r.Position.Y : (sides & MenuSide.Bottom) != 0 ? r.End.Y : r.GetCenter().Y);

    /// <summary>Every handle there is now, with where it is and whether it can be dragged as things stand.</summary>
    public IReadOnlyList<(MenuGrip Grip, Vector2 At, bool IsFree)> Handles()
    {
        if (!preview.CanPick || Frame is not { } frame || Hold is not { } hold || Place is not { } place || preview.Shown?.Elements.GetValueOrDefault(Picked!) is not { } e)
            return [];
        var all = new List<(MenuGrip, Vector2, bool)>();
        var seen = frame;
        // The middle of a side is that of what's in sight of it.
        if (frame.Intersects(new Rect2(Vector2.Zero, preview.Size)))
            seen = frame.Intersection(new Rect2(Vector2.Zero, preview.Size));
        if (!IsOfRoom)
        {
            foreach (var sides in Corners.Concat(Edges))
            {
                if ((hold.Sides & sides) == sides)
                    all.Add((new(MenuGripKind.Side, sides), InSight(On(sides)), WhyNot is null && hold.WhyNot(sides) is null));
            }
            return all;
        }
        var scale = preview.PixelsAUnit;
        var (padding, margin) = (e.Padding ?? default, e.Margin ?? default);
        foreach (var side in Edges)
        {
            var (way, within, beyond) = side switch
            {
                MenuSide.Left => (Vector2.Left, padding.Left, margin.Left), MenuSide.Top => (Vector2.Up, padding.Top, margin.Top), MenuSide.Right => (Vector2.Right, padding.Right, margin.Right), _ => (Vector2.Down, padding.Bottom, margin.Bottom),
            };
            // Each a little off its edge, so that the two are apart where both are nothing.
            var at = On(side);
            all.Add((new(MenuGripKind.Padding, side), InSight(at - way * Math.Max(within * scale, Handle)), WhyNot is null));
            all.Add((new(MenuGripKind.Margin, side), InSight(at + way * Math.Max(beyond * scale, Handle)), WhyNot is null));
        }
        if (GapAt(e, place) is { } gap)
            all.Add((new(MenuGripKind.Gap), gap.GetCenter(), WhyNot is null));
        return all;

        Vector2 On(MenuSide sides) => new((sides & (MenuSide.Left | MenuSide.Right)) != 0 ? AtSides(frame, sides).X : seen.GetCenter().X, (sides & (MenuSide.Top | MenuSide.Bottom)) != 0 ? AtSides(frame, sides).Y : seen.GetCenter().Y);
    }

    /// <summary>The first gap in a stack, or null where there's nothing to be between.</summary>
    private Rect2? GapAt(MenuElement e, MenuPlace place) => Gaps(e, place).Cast<Rect2?>().FirstOrDefault();

    private IEnumerable<Rect2> Gaps(MenuElement e, MenuPlace place)
    {
        // What a part has in it is spaced by the part.
        if (e.Stack is not { } stack || e.Menu is not null || preview.Shown is not { } menu)
            yield break;
        // A list's rows are what's in it; anything else has them each once.
        var inIt = e.Rows is null ? preview.Places.Where(p => p.Row == place.Row && menu.Elements.GetValueOrDefault(p.Element)?.Parent == Picked).Select(p => p.Box).ToList()
            : [.. preview.Places.Where(p => menu.Elements.GetValueOrDefault(p.Element)?.Parent == Picked).GroupBy(p => p.Row).Select(g => new ScreenRect(g.Min(p => p.Box.Left), g.Min(p => p.Box.Top), g.Max(p => p.Box.Right), g.Max(p => p.Box.Bottom)))];
        var isAcross = stack == MenuStack.Row;
        inIt = [.. inIt.OrderBy(b => isAcross ? b.Left : b.Top)];
        for (var i = 1; i < inIt.Count; i++)
        {
            var (a, b) = (inIt[i - 1], inIt[i]);
            var middle = isAcross ? (a.Right + b.Left) / 2f : (a.Bottom + b.Top) / 2f;
            var (from, to) = (middle - e.Gap / 2f, middle + e.Gap / 2f);
            var corner = preview.Here(isAcross ? new(from, place.Box.Top) : new(place.Box.Left, from));
            yield return new Rect2(corner, preview.Here(isAcross ? new(to, place.Box.Bottom) : new(place.Box.Right, to)) - corner);
        }
    }

    /// <summary>What there is to take hold of at a point, or null for nothing.</summary>
    public MenuGrip? GripAt(Vector2 at)
    {
        MenuGrip? found = null;
        var nearest = Reach + 0.5f;
        foreach (var (grip, there, _) in Handles())
        {
            var off = (at - there).Abs();
            if (Math.Max(off.X, off.Y) is var far && far < nearest)
                (found, nearest) = (grip, far);
        }
        if (found is not null)
            return found;
        if (Frame is not { } frame || Hold is not { } hold)
            return null;
        // A side is one along the whole of it.
        foreach (var side in IsOfRoom ? [] : Edges.Where(s => (hold.Sides & s) != 0))
        {
            var on = AtSides(frame, side);
            if (side is MenuSide.Left or MenuSide.Right ? Math.Abs(at.X - on.X) <= Edge && at.Y >= frame.Position.Y && at.Y <= frame.End.Y : Math.Abs(at.Y - on.Y) <= Edge && at.X >= frame.Position.X && at.X <= frame.End.X)
                return new(MenuGripKind.Side, side);
        }
        if (!frame.HasPoint(at) && !IsInRow(at))
            return null;
        return new(hold.Stack is not null && !IsOffPlace ? MenuGripKind.Turn : MenuGripKind.Move);
    }

    /// <summary>Whether a point is on it in another row of its list, which is then the one that's held.</summary>
    private bool IsInRow(Vector2 at)
    {
        if (preview.Places.FirstOrDefault(p => p.Element == Picked && RectOf(p.Box).HasPoint(at)) is not { } place)
            return false;
        Row = place.Row;
        return true;
    }

    private static Control.CursorShape CursorOf(MenuGrip? grip) => grip switch
    {
        null => Control.CursorShape.Arrow,
        { Kind: MenuGripKind.Move or MenuGripKind.Turn } => Control.CursorShape.Move,
        { Kind: MenuGripKind.Gap } => Control.CursorShape.Drag,
        { Sides: MenuSide.Left or MenuSide.Right } => Control.CursorShape.Hsize,
        { Sides: MenuSide.Top or MenuSide.Bottom } => Control.CursorShape.Vsize,
        { Sides: (MenuSide.Left | MenuSide.Top) or (MenuSide.Right | MenuSide.Bottom) } => Control.CursorShape.Fdiagsize,
        _ => Control.CursorShape.Bdiagsize,
    };

    // ---- Drawing them ------------------------------------------------------------------------------------------------------------

    public void Draw(Control over)
    {
        if (!preview.CanPick || Place is not { } place || preview.Shown?.Elements.GetValueOrDefault(Picked!) is not { } e)
            return;
        DrawRoom(over, e, place);
        // Out of the way of what's being dragged.
        if (!IsBusy)
        {
            foreach (var (grip, at, isFree) in Handles())
            {
                var color = grip.Kind switch { MenuGripKind.Padding => OfPadding, MenuGripKind.Margin => OfMargin, MenuGripKind.Gap => OfGap, _ => Line };
                var square = new Rect2((at - new Vector2(Handle, Handle) / 2).Round(), new Vector2(Handle, Handle));
                over.DrawRect(square.Grow(1), Under);
                over.DrawRect(square, isFree ? color : new Color(0.16f, 0.18f, 0.22f));
                if (!isFree)
                    over.DrawRect(square, color with { A = 0.7f }, filled: false, width: 1);
            }
            return;
        }
        foreach (var guide in _drag?.Guides ?? [])
        {
            // Drawn where what it's in is now, as a list that has scrolled has its rows elsewhere than they're laid out.
            var off = new Vector2(place.Carried.X, place.Carried.Y);
            var (from, to) = guide.IsDown ? (new Vector2(guide.At, guide.From), new Vector2(guide.At, guide.To)) : (new Vector2(guide.From, guide.At), new Vector2(guide.To, guide.At));
            over.DrawLine(preview.Here(from + off), preview.Here(to + off), Guide, 1);
        }
        Write(over, place);
    }

    /// <summary>How far it has gone or how large it is, by the pointer or by what the arrows move.</summary>
    private void Write(Control over, MenuPlace place)
    {
        var words = _drag switch
        {
            null => MenuDrag.Way(_nudged.X, _nudged.Y),
            { Grip.Kind: MenuGripKind.Turn } => "",
            { Grip.Kind: MenuGripKind.Side } => string.Create(CultureInfo.InvariantCulture, $"{place.Box.Right - place.Box.Left} × {place.Box.Bottom - place.Box.Top}"),
            { Says: var says } => says,
        };
        if (words.Length == 0)
            return;
        var font = over.GetThemeDefaultFont();
        var size = font.GetStringSize(words, fontSize: 13) + new Vector2(10, 4);
        var at = (_drag is null ? RectOf(place.Box).End : _pointer) + new Vector2(14, 14);
        at = at.Clamp(Vector2.Zero, (preview.Size - size).Max(Vector2.Zero));
        over.DrawRect(new Rect2(at, size), new Color(0.08f, 0.09f, 0.12f, 0.9f));
        over.DrawString(font, at + new Vector2(5, 2 + font.GetAscent(13)), words, fontSize: 13);
    }

    /// <summary>Its padding, its margin and its gaps, each in a colour of its own.</summary>
    private void DrawRoom(Control over, MenuElement e, MenuPlace place)
    {
        var strength = IsOfRoom ? 0.4f : 0.16f;
        var (box, scale) = (RectOf(place.Box), preview.PixelsAUnit);
        if (e.Padding is { } p)
            Ring(new Rect2(box.Position + new Vector2(p.Left, p.Top) * scale, box.Size - new Vector2(p.Left + p.Right, p.Top + p.Bottom) * scale), box, OfPadding);
        // Less than none draws it over what's beside it, and has no room to show.
        if (e.Margin is { } m)
            Ring(box, box.GrowIndividual(Math.Max(m.Left, 0) * scale, Math.Max(m.Top, 0) * scale, Math.Max(m.Right, 0) * scale, Math.Max(m.Bottom, 0) * scale), OfMargin);
        if (e.Gap > 0)
        {
            foreach (var gap in Gaps(e, place))
                over.DrawRect(gap, OfGap with { A = strength });
        }

        void Ring(Rect2 inner, Rect2 outer, Color color)
        {
            color.A = strength;
            inner = new Rect2(inner.Position, inner.Size.Max(Vector2.Zero));
            over.DrawRect(new Rect2(outer.Position, new(outer.Size.X, inner.Position.Y - outer.Position.Y)), color);
            over.DrawRect(new Rect2(new(outer.Position.X, inner.End.Y), new(outer.Size.X, outer.End.Y - inner.End.Y)), color);
            over.DrawRect(new Rect2(new(outer.Position.X, inner.Position.Y), new(inner.Position.X - outer.Position.X, inner.Size.Y)), color);
            over.DrawRect(new Rect2(new(inner.End.X, inner.Position.Y), new(outer.End.X - inner.End.X, inner.Size.Y)), color);
        }
    }
}
