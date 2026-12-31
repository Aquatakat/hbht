using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// An element that keeps what it showed for a while as something else comes (docs/systems/menus.md#a-change). What it showed is the last layout's, which goes on moving and pulsing as it goes.
/// </summary>
/// <remarks>
/// Each change is a turn from one page to the next, and those that aren't over add up, as the original's menus' do in the port (<see cref="Ui.MenuBlend{T}"/>): the shares of what's fading always come to 1, and
/// what slides goes past everything in between. A page that's come back to is the same page, so that nothing is drawn twice.
/// </remarks>
/// <param name="values">What it goes by, as of this layout.</param>
/// <param name="mover">Its own, which moves and fades what it shows now.</param>
internal sealed class MenuChanger(MenuPlan.Part part, int row, object? key, object?[] values, MenuMover mover)
{
    /// <summary>The most turns that it's in at once. Changed any faster, the oldest is over.</summary>
    private const int MostTurns = 16;

    /// <summary>What it showed at one time.</summary>
    internal sealed class Page(object?[] values)
    {
        public object?[] Values => values;

        /// <summary>Its element's mover, and what was in it, each after what it's in. Null for the page that's shown now, which is in the layout.</summary>
        public MenuMover? Mover;
        public IReadOnlyList<MenuPiece> Pieces = [];
        public IReadOnlyList<MenuMover> Movers = [];
        public IReadOnlyList<MenuClip> Clips = [];
        public IReadOnlyList<MenuChanger> Changers = [];
        /// <summary>What cuts all of it, by what the element is in.</summary>
        public MenuClip? Cut;
        /// <summary>Where what it's in was laid out.</summary>
        public int X, Y;
    }

    /// <summary>A change that isn't over: the page that was left, where in the row of pages that was, which way it went, and when.</summary>
    private readonly record struct Turn(Page Left, int At, int Way, int From);

    private readonly List<Turn> _turns = [];
    // What a menu that's refused asks for is no time at all.
    private readonly float _ticks = part.Element.Change!.Ticks is > 0 and <= MenuRecord.Longest ? part.Element.Change.Ticks : 0;
    private Page _now = new(values);
    private int _at;

    public MenuPlan.Part Part => part;
    public MenuMover Mover => mover;

    /// <summary>Where in the layout's pieces those of what it shows now are, what cuts it, and where what it's in is.</summary>
    public int PiecesFrom, PiecesTo, X, Y;
    public MenuClip? Cut;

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
        var page = _now;
        (page.Mover, page.Cut, page.X, page.Y) = (mover, Cut, X, Y);
        page.Pieces = laid.Pieces.GetRange(PiecesFrom, PiecesTo - PiecesFrom);
        page.Movers = [.. laid.Movers.Where(m => m.IsWithin(mover))];
        page.Clips = [.. laid.Clips.Where(c => c.Mover?.IsWithin(mover) == true)];
        page.Changers = [.. laid.Changers.Where(c => c != this && c.Mover.IsWithin(mover))];
        foreach (var its in page.Movers)
            its.StopScrolling(tick);
    }

    /// <summary>The pages that are going, the first to have been left first, which are drawn under what's there now.</summary>
    public IEnumerable<Page> Leaving => _turns.Select(t => t.Left).Where(p => p != _now).Distinct();

    /// <summary>Puts the pages that are going in what it's in now.</summary>
    public void Join(MenuMover? above, MenuClip? clip)
    {
        foreach (var page in Leaving)
        {
            page.Mover!.JoinTo(above, X - page.X, Y - page.Y);
            page.Cut?.JoinTo(clip);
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
        return _turns.Count > 0 && tick - _turns[^1].From < _ticks;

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
    public bool StepLeaving(IMenuModel model, int tick, bool onLines)
    {
        var isMoving = false;
        for (var i = 0; i < _turns.Count; i++)
        {
            var page = _turns[i].Left;
            if (page == _now || IsBefore(page, i))
                continue;
            isMoving |= StepAll(page.Changers, page.Movers, page.Clips, page.Cut, model, tick, onLines);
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

    /// <summary>Works out where everything in a layout, or in a page of one, is at a tick. Whether any of it is on its way.</summary>
    /// <param name="cut">What cuts all of it, for a page.</param>
    public static bool StepAll(IReadOnlyList<MenuChanger> changers, IReadOnlyList<MenuMover> movers, IReadOnlyList<MenuClip> clips, MenuClip? cut, IMenuModel model, int tick, bool onLines)
    {
        var isMoving = false;
        for (var i = 0; i < changers.Count; i++)
            isMoving |= changers[i].Step(tick, onLines);
        for (var i = 0; i < movers.Count; i++)
            isMoving |= movers[i].Step(model, tick, onLines);
        cut?.Step(onLines);
        for (var i = 0; i < clips.Count; i++)
            clips[i].Step(onLines);
        for (var i = 0; i < changers.Count; i++)
            isMoving |= changers[i].StepLeaving(model, tick, onLines);
        return isMoving;
    }
}
