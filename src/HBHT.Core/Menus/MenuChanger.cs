using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// An element that keeps what it showed for a while as something else comes (docs/systems/menus.md#a-change). What it showed is the last layout's, which goes on moving and pulsing as it goes.
/// </summary>
/// <remarks>
/// Each change is a turn from one page to the next, and those that aren't over add up: the shares of what's fading always come to 1, and
/// what slides goes past everything in between. A page that's come back to is the same page, so that nothing is drawn twice.
/// </remarks>
/// <param name="values">What it goes by, as of this layout.</param>
/// <param name="ticks">How many ticks it takes, as of this layout. What's on its way goes on by that.</param>
/// <param name="mover">Its own, which moves and fades what it shows now.</param>
internal sealed class MenuChanger(MenuPlan.Part part, int row, object? key, object?[] values, int ticks, MenuMover mover)
{
    /// <summary>The most turns that it's in at once. Changed any faster, the oldest is over.</summary>
    private const int MostTurns = 16;

    /// <summary>What it showed at one time.</summary>
    internal sealed class Page(object?[] values)
    {
        public object?[] Values => values;

        /// <summary>Its element's mover, and what was in it. Null and nothing for the page that's shown now, which is in the layout.</summary>
        public MenuMover? Mover;
        public MenuMade Its = new();
        /// <summary>Where what it's in was laid out.</summary>
        public int X, Y;
    }

    /// <summary>A change that isn't over: the page that was left, where in the row of pages that was, which way it went, and when.</summary>
    private readonly record struct Turn(Page Left, int At, int Way, int From);

    private readonly List<Turn> _turns = [];
    // What a menu that's refused asks for is no time at all.
    private readonly float _ticks = ticks is > 0 and <= MenuRecord.Longest ? ticks : 0;
    private Page _now = new(values);
    private int _at;

    public MenuPlan.Part Part => part;
    public MenuMover Mover => mover;

    /// <summary>Between which marks of the layout what it shows now was made, what cuts it, and where what it's in is.</summary>
    public MenuMark From, To;
    public int X, Y;
    public MenuClip? Cut;

    /// <summary>Whether it was on its way from one thing to another when it was last worked out.</summary>
    public bool IsChanging { get; private set; }

    public bool IsOf(MenuChanger other) => ReferenceEquals(part, other.Part) && MenuMover.IsSameRow(row, key, other.Row, other.Key);
    private int Row => row;
    private object? Key => key;

    /// <summary>Whether an element that was there in the last layout went by something else then.</summary>
    public static bool IsOther(MenuPlan.Part part, int row, object? key, object?[] values, MenuLayout.Laid? before) =>
        before?.Changers.Find(c => ReferenceEquals(part, c.Part) && MenuMover.IsSameRow(row, key, c.Row, c.Key)) is { } last && !values.AsSpan().SequenceEqual(last._now.Values);

    /// <summary>Goes on from the last layout: with the turns that aren't over, and with another if what it goes by is otherwise.</summary>
    /// <param name="before">The last layout, or null for one that starts afresh.</param>
    /// <param name="isSeen">Whether the menu was there to be seen.</param>
    /// <param name="from">The tick that what has changed sets out at.</param>
    public void GoOn(MenuLayout.Laid? before, bool isSeen, int from)
    {
        if (before?.Changers.Find(c => c.IsOf(this)) is not { } last)
            return;
        (_now, _at) = (last._now, last._at);
        _turns.AddRange(last._turns.Where(t => from - t.From < _ticks));
        if (values.AsSpan().SequenceEqual(last._now.Values))
            return;
        if (!isSeen)
        {
            _turns.Clear();
            _now = new Page(values);
            return;
        }
        last.Keep(before, from);
        var way = WayOf(last._now.Values);
        if (_turns.Count == MostTurns)
            _turns.RemoveAt(0);
        _turns.Add(new Turn(last._now, _at, way, from));
        _at += way;
        // One that slides is only the same page where it's in the same place.
        _now = _turns.Find(t => t.Left.Values.AsSpan().SequenceEqual(values) && (part.Element.Change!.How == MenuChangeHow.Fade || t.At == _at)).Left ?? new Page(values);
    }

    /// <summary>On, but back where the first number that's otherwise is less than it was.</summary>
    private int WayOf(object?[] was)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] is int or float or bool && MenuBinding.Number(values[i]) != MenuBinding.Number(was[i]))
                return MenuBinding.Number(values[i]) < MenuBinding.Number(was[i]) ? -1 : 1;
        }
        return 1;
    }

    /// <summary>Has what it shows be a page of its own, which a layout after this one can go on drawing.</summary>
    private void Keep(MenuLayout.Laid laid, int tick)
    {
        var (page, its) = (_now, new MenuMade { Cut = Cut });
        (page.Mover, page.X, page.Y, page.Its) = (mover, X, Y, its);
        its.Pieces.AddRange(laid.Pieces.GetRange(From.Pieces, To.Pieces - From.Pieces));
        its.Groups.AddRange(laid.Groups.GetRange(From.Groups, To.Groups - From.Groups));
        its.Scenes.AddRange(laid.Scenes.GetRange(From.Scenes, To.Scenes - From.Scenes));
        its.Screens.AddRange(laid.Screens.GetRange(From.Screens, To.Screens - From.Screens));
        its.Movers.AddRange(laid.Movers.Where(m => m.IsWithin(mover)));
        its.Clips.AddRange(laid.Clips.Where(c => c.Mover?.IsWithin(mover) == true));
        its.Changers.AddRange(laid.Changers.Where(c => c != this && c.Mover.IsWithin(mover)));
        foreach (var moving in its.Movers)
            moving.StopScrolling(tick);
    }

    /// <summary>The pages that are going, the first to have been left first, which are drawn under what's there now.</summary>
    public IEnumerable<Page> Leaving => _turns.Select(t => t.Left).Where(p => p != _now).Distinct();

    /// <summary>Puts the pages that are going in what it's in now.</summary>
    public void Join(MenuMover? above, MenuClip? clip)
    {
        foreach (var page in Leaving)
        {
            page.Mover!.JoinTo(above, X - page.X, Y - page.Y);
            page.Its.Cut?.JoinTo(clip);
        }
    }

    /// <summary>Works out how far along its pages are at a tick. Whether any is still on its way.</summary>
    /// <param name="onLines">Whether a page goes on whole units, so that its pictures and its text stay together.</param>
    public bool Step(int tick, bool onLines)
    {
        var (change, ease) = (part.Element.Change!, part.Element.Ease);
        var isSliding = change.How == MenuChangeHow.Slide;
        for (var i = 0; i < _turns.Count; i++)
            _turns[i].Left.Mover!.Share = 0;
        var (left, off) = (1f, 0f);
        foreach (var turn in _turns)
        {
            var still = MenuEasing.Left(ease, 1, tick - turn.From, _ticks);
            if (turn.Left != _now)
                turn.Left.Mover!.Share += left - (1 - still);
            else
                _shareOfNow += left - (1 - still);
            (left, off) = (1 - still, off + turn.Way * still);
        }
        (mover.Share, _shareOfNow) = (isSliding ? 1 : left + _shareOfNow, 0);
        Slide(mover, 0);
        for (var i = 0; isSliding && i < _turns.Count; i++)
        {
            var (page, at) = (_turns[i].Left, _turns[i].At);
            if (page == _now)
                continue;
            // One that another has come to the place of is gone, as is one whose turns are over.
            var isThere = page.Mover!.Share > 0 && at != _at;
            for (var j = i + 1; j < _turns.Count; j++)
                isThere &= _turns[j].At != at || _turns[j].Left == page;
            Slide(page.Mover, at - _at);
            page.Mover.IsGone = !isThere;
        }
        if (isSliding)
        {
            foreach (var turn in _turns)
            {
                if (turn.Left != _now)
                    turn.Left.Mover!.Share = turn.Left.Mover.IsGone ? 0 : 1;
            }
        }
        return IsChanging = _turns.Count > 0 && tick - _turns[^1].From < _ticks;

        // Each a whole page from the next, however far they have all gone.
        void Slide(MenuMover of, int pages)
        {
            var (x, y) = isSliding ? (off * change.X, off * change.Y) : (0, 0);
            if (onLines)
                (x, y) = (MathF.Floor(x), MathF.Floor(y));
            (of.SlideX, of.SlideY) = isSliding ? (x + (float)pages * change.X, y + (float)pages * change.Y) : (0, 0);
        }
    }

    private float _shareOfNow;

    /// <summary>Works out where what's in the pages that are going is, once all that's in the layout has been. Whether any of that is on its way by itself.</summary>
    /// <param name="its">What the element is in.</param>
    public bool StepLeaving(in MenuStep by, MenuMade its, ref bool isOther)
    {
        var isMoving = false;
        for (var i = 0; i < _turns.Count; i++)
        {
            var page = _turns[i].Left;
            if (page == _now || IsBefore(page, i))
                continue;
            page.Its.In = its;
            isMoving |= page.Its.Step(by, ref isOther);
        }
        return isMoving;
    }

    private bool IsBefore(Page page, int turn)
    {
        for (var i = 0; i < turn; i++)
        {
            if (_turns[i].Left == page)
                return true;
        }
        return false;
    }
}
