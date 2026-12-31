using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>Where a list that scrolls is, for another run of its menu to have it there: which of its rows is how far down from the top of what's in sight, and the row the cursor was on.</summary>
public readonly record struct MenuScrolled(string Element, string List, int Row, int Down, int Cursor);

/// <summary>
/// A list that scrolls (docs/systems/menus.md#a-list-that-scrolls): how tall each of its rows is, which of them are in sight, and the way there. It lasts from one layout to the next, and it's the view's, as the
/// core knows only which row the cursor is on.
/// </summary>
/// <remarks>All of a list's rows are measured, and only those in sight, or about to be, are laid out, so one of thousands is as quick as a short one once it has been.</remarks>
internal sealed class MenuScroller(string list, MenuScroll scroll, MenuEase ease, MenuClipping? clip = null)
{
    /// <summary>The most ways it's on at once. Pressed any faster, the oldest is over.</summary>
    private const int MostWays = 16;

    /// <summary>What a row said when it was measured, and how tall it was, with its place in the list.</summary>
    private struct Row
    {
        public object?[]? Said;
        public int Height, Top;
        /// <summary>Whether there's nothing in it, so that it has no room and no gap.</summary>
        public bool IsNone;
    }

    private Row[] _rows = [];
    private object?[] _about = [];
    private int _gap, _window, _cursor;
    // Where the last row that there's anything in ends, of those measured so far.
    private int _end;
    // The row the cursor was on as the wheel or the pointer moved it: until it's on another, the view stays where they left it.
    private int? _heldAt;
    // Where it's to be once its rows are measured, by one of them.
    private MenuScrolled? _stays;
    // Each way it's still on: how far off that was as it set out, and when. They add up.
    private readonly List<(float Off, int From)> _ways = [];

    // What a menu that's refused asks for is no time at all.
    private readonly float _ticks = scroll.Ticks is > 0 and <= MenuRecord.Longest ? scroll.Ticks : 0;

    // How far past its edges its clip lets its rows be seen, where that's a number.
    private readonly float _above = Past(clip?.Top), _below = Past(clip?.Bottom);

    private static float Past(MenuValue<float>? by) => by?.Given is < 0 and var past ? Math.Min(-past, MenuRecord.Furthest) : 0;

    // For one that goes by a pace, the way it's on: where from, when, how far it goes in a tick, and how many it takes.
    private readonly float _pace = scroll.Pace is > 0 and <= MenuRecord.Furthest and var pace ? pace : 0;
    private (float At, int From, float Speed, int Ticks) _way;

    // How far down its first row is, and how much room there is after its last.
    private readonly int _ends = Math.Clamp(scroll.Ends, 0, MenuRecord.Furthest);

    // For one that's read, whether it has been put where it starts, and how far the player had gone down it by the last look (IMenuModel.Steps).
    private bool _hasBegun;
    private int _steps;

    /// <summary>Whether it goes by what's in sight, and not by the cursor.</summary>
    public bool IsRead => scroll.Keep == MenuKeep.Reading;

    /// <summary>The model's list that it is.</summary>
    public string List => list;

    /// <summary>How many rows it has, and how tall they are with the gaps between them.</summary>
    public int Count { get; private set; }
    public int Total => Count == 0 ? 0 : _end + _ends;

    /// <summary>How far down its rows the view starts, once it's there.</summary>
    public int Target { get; private set; }

    /// <summary>Whether there are rows above those in sight, or below, once it's there.</summary>
    public bool IsAbove => Target > 0;
    public bool IsBelow => Target < Furthest;

    private int Furthest => Math.Max(0, Total - _window);

    /// <summary>The layout it was last in, by its number.</summary>
    public int LaidIn { get; set; } = -1;

    /// <summary>Whether it wasn't in the one before that.</summary>
    public bool IsNew { get; set; }

    /// <summary>The rows to lay out: those in sight at any time on the way to where it's going.</summary>
    public (int First, int Count) Shown { get; private set; }

    public int TopOf(int row) => _rows[row].Top;
    public int HeightOf(int row) => _rows[row].Height;

    /// <summary>Starts measuring the rows.</summary>
    /// <param name="about">What the rows' heights go by besides their own values: how wide they are, and what of the menu's they show.</param>
    public void Begin(int count, int gap, object?[] about)
    {
        if (!about.AsSpan().SequenceEqual(_about))
            Array.Clear(_rows);
        (_about, _gap, _end, Count) = (about, gap, 0, count);
        if (_rows.Length < count)
            Array.Resize(ref _rows, Math.Max(count, _rows.Length * 2));
    }

    /// <summary>Has a row be as tall as it was if it says the same, or else measured. They're told in order.</summary>
    /// <param name="said">What it says, whose own array is kept only where it has changed.</param>
    /// <param name="height">How tall a row is, or null for one with nothing in it.</param>
    public void Measure(int row, object?[] said, Func<int, int?> height)
    {
        ref var its = ref _rows[row];
        if (its.Said is null || !said.AsSpan().SequenceEqual(its.Said))
        {
            var tall = height(row);
            (its.Said, its.Height, its.IsNone) = ([.. said], tall ?? 0, tall is null);
        }
        // One with nothing in it is where the next is to be.
        its.Top = row == 0 ? _ends : _rows[row - 1] is { IsNone: true } none ? none.Top : (int)Math.Min((long)_end + _gap, int.MaxValue / 4);
        if (!its.IsNone)
            _end = its.Top + its.Height;
    }

    /// <summary>Has it start from its first row again, as what it lists is another's. One that's to stay by a row does.</summary>
    public void Restart()
    {
        (Target, _heldAt, _hasBegun, _way) = (0, null, false, default);
        _ways.Clear();
    }

    /// <summary>Works out where the view is to be, once the rows are measured and it's known how much room there is.</summary>
    /// <param name="cursor">The row the cursor is on, or −1 for none.</param>
    /// <param name="isAtOnce">Whether it's there at once, as in a menu that has only just come up.</param>
    /// <param name="from">The tick it sets out at.</param>
    public void Settle(int window, int cursor, bool isAtOnce, int from)
    {
        (_window, _cursor) = (window, cursor);
        if (_stays is { } there)
        {
            _hasBegun = true;
            (Target, _heldAt, _stays) = (there.Row < Count ? _rows[there.Row].Top - there.Down : 0, there.Cursor, null);
            Target = Math.Clamp(Target, 0, Furthest);
        }
        if (cursor != _heldAt)
            _heldAt = null;
        var to = _heldAt is null && cursor >= 0 && cursor < Count && !(IsRead && _hasBegun) ? For(cursor) : Target;
        _hasBegun = true;
        Go(Math.Clamp(to, 0, Furthest), from);
        if (isAtOnce)
        {
            _ways.Clear();
            _way = (Target, from, 0, 0);
        }
        ShowFrom(from);
    }

    /// <summary>Has it be where another was, until the cursor goes to another row.</summary>
    public void StayAt(MenuScrolled there) => _stays = there;

    /// <summary>Where it is, or is going, by a row that's in sight there, or by the first that is.</summary>
    public MenuScrolled Now(string element, int row)
    {
        row = row >= 0 && row < Count && _rows[row].Top < Target + _window && _rows[row].Top + _rows[row].Height > Target ? row : Math.Min(After(Target), Count - 1);
        return new(element, list, row, _rows[row].Top - Target, _cursor);
    }

    /// <summary>Where the view starts so that a row is where it's to be kept.</summary>
    private int For(int row)
    {
        var (top, height, step) = (_rows[row].Top, _rows[row].Height, Math.Max(scroll.Step ?? 1, 1));
        if (IsRead)
            return top + height <= _window ? 0 : top >= Furthest ? Furthest : top;
        // Its beginning, for one that there's no room for.
        if (height >= _window)
            return top;
        if (scroll.Keep == MenuKeep.Middle)
            return (int)Math.Floor((top + height / 2.0 - _window / 2.0) / step) * step;
        // The room at either end is in sight with the row that it's beside.
        if (_ends > 0 && (row == 0 || row == Count - 1))
            return row == 0 ? 0 : Furthest;
        if (top < Target)
            return top / step * step;
        return top + height > Target + _window ? (top + height - _window + step - 1) / step * step : Target;
    }

    private void Go(int to, int from)
    {
        if (to == Target)
            return;
        if (_pace > 0)
        {
            // One that's read is there as soon as the longer of its two ways would have been, so that presses don't outrun it. One with a cursor keeps to its pace.
            var left = IsRead ? Math.Max(_way.From + _way.Ticks - from, 0) : int.MaxValue;
            var ticks = Math.Max((int)MathF.Ceiling(Math.Abs(to - Target) / _pace), left);
            // From no further than one that takes a time does, or for a cursor's, than a long list of the game's is from its one end to the other.
            var far = (IsRead ? 2 : 12) * _window;
            var at = Math.Clamp(At(from, out _), to - far, to + far);
            _way = (at, from, Math.Max(_pace, MathF.Ceiling(Math.Abs(to - at) / Math.Max(ticks, 1))), ticks);
        }
        else if (_ticks > 0)
        {
            if (_ways.Count == MostWays)
                _ways.RemoveAt(0);
            // From no further than two of its own heights, as it's too fast to read there, and all it goes by has to be laid out.
            _ways.Add((Math.Clamp(Target - to, -2 * _window, 2 * _window), from));
        }
        Target = to;
    }

    /// <summary>Whichever rows are in sight at a tick or later. What each way has left to go is less than what those after it have, so the view is never past the furthest that the last few of them come to.</summary>
    private void ShowFrom(int tick)
    {
        _ways.RemoveAll(w => tick - w.From >= _ticks);
        double least = Target, most = Target, sum = Target;
        if (_pace > 0)
            (least, most) = At(tick, out _) is var now ? (Math.Min(least, now), Math.Max(most, now)) : default;
        for (var i = _ways.Count - 1; i >= 0; i--)
        {
            sum += _ways[i].Off;
            (least, most) = (Math.Min(least, sum), Math.Max(most, sum));
        }
        // What's between two rows is the first's to be pointed at.
        var first = After(least - _above - _gap);
        var end = first;
        while (end < Count && _rows[end].Top < most + _window + _below)
            end++;
        Shown = (first, end - first);
    }

    /// <summary>The first row that ends past a place.</summary>
    private int After(double place)
    {
        var (low, high) = (0, Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (_rows[middle].Top + _rows[middle].Height > place)
                high = middle;
            else
                low = middle + 1;
        }
        return low;
    }

    /// <summary>How far down its rows the view starts at a tick, and whether it's still on its way.</summary>
    public float At(int tick, out bool isMoving)
    {
        if (_pace > 0)
        {
            var gone = _way.Speed * Math.Max(tick - _way.From, 0);
            isMoving = Math.Abs(Target - _way.At) > gone;
            return !isMoving ? Target : _way.At < Target ? _way.At + gone : _way.At - gone;
        }
        (var at, isMoving) = ((float)Target, false);
        foreach (var (off, from) in _ways)
        {
            var left = MenuEasing.Left(ease, off, tick - from, _ticks);
            isMoving |= tick - from < _ticks;
            at += left;
        }
        return at;
    }

    /// <summary>The row that's so far down the list, as far as where the next begins, or null for past its last and in the room at its ends.</summary>
    public int? RowAt(float down)
    {
        if (!(down >= _ends && down < _end))
            return null;
        var (low, high) = (0, Count - 1);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (_rows[middle].Top <= down)
                low = middle;
            else
                high = middle - 1;
        }
        return low;
    }

    /// <summary>Has the view stay where it is while the cursor is on a row, as the pointer put it there.</summary>
    public void HoldAt(int cursor) => _heldAt = cursor;

    /// <summary>
    /// For one that's read, goes on as the player has since the last look: a step for each time they went up or down, and while they hold a way, another as soon as it's there. Whether it's to be laid out again.
    /// </summary>
    /// <param name="steps">How far they've gone down it (<see cref="IMenuModel.Steps"/>).</param>
    /// <param name="held">Which way they hold (<see cref="IMenuModel.Held"/>).</param>
    /// <param name="last">The tick of the last look.</param>
    public bool Read(int steps, int held, int last, int tick)
    {
        var was = Target;
        var by = steps - _steps;
        _steps = steps;
        for (; by != 0; by -= Math.Sign(by))
            Go(Next(Math.Sign(by)), last);
        for (; held != 0 && last < tick; last++)
        {
            At(last, out var isMoving);
            if (isMoving)
                continue;
            var next = Next(held);
            if (next == Target)
                break;
            Go(next, last + 1);
        }
        return Target != was;
    }

    /// <summary>
    /// Where the view of one that's read goes next: down until the foot of the first row that isn't wholly in sight is, or up until the top of the first above is, and at the ends to the room there. It's never further than
    /// what's in sight now, so that none of a row that's taller is passed over.
    /// </summary>
    private int Next(int way)
    {
        if (way > 0)
        {
            var foot = Target + _window;
            for (var i = After(foot - 1); i < Count; i++)
            {
                if (_rows[i].Top + _rows[i].Height > foot)
                    return Math.Min(Math.Min(_rows[i].Top + _rows[i].Height - _window, Target + Math.Max(_window, 1)), Furthest);
            }
            return Furthest;
        }
        for (var i = Math.Min(After(Target), Count - 1); i >= 0; i--)
        {
            if (_rows[i].Top < Target)
                return Math.Max(_rows[i].Top, Target - Math.Max(_window, 1));
        }
        return 0;
    }

    /// <summary>Moves the view by the wheel: a row's worth for each notch, or what's in sight of one that's taller. The cursor stays, in sight or not, unless the list carries it. Whether there was anywhere to go.</summary>
    /// <param name="from">The tick it sets out at.</param>
    /// <param name="isPointedAt">Whether the pointer is on it, which has the cursor go by that and not by what's in sight.</param>
    /// <param name="carried">The row the cursor is to be put on, or null for the one it's on.</param>
    public bool Turn(int notches, int from, bool isPointedAt, out int? carried)
    {
        carried = null;
        if (IsRead)
        {
            var was = Target;
            for (; notches != 0; notches -= Math.Sign(notches))
                Go(Next(Math.Sign(notches)), from);
            return Target != was;
        }
        var to = Target;
        for (; notches != 0; notches -= Math.Sign(notches))
        {
            var isDown = notches > 0;
            var next = isDown ? to + _window : to - _window;
            if (scroll.Step is > 0 and var step)
                next = isDown ? to + step : to - step;
            else
            {
                for (var i = After(to - (isDown ? 0 : _window)); i < Count && (isDown ? _rows[i].Top <= to + Math.Max(_window, _gap + 1) : _rows[i].Top < to); i++)
                {
                    // One that has only what's before it in sight above it is where the view is already.
                    if (isDown && _rows[i].Top > to + _gap)
                    {
                        next = _rows[i].Top;
                        break;
                    }
                    if (!isDown && _rows[i].Top >= to - _window)
                        next = _rows[i].Top;
                }
            }
            to = Math.Clamp(next, 0, Furthest);
        }
        var hasGone = to != Target;
        Go(to, from);
        ShowFrom(from);
        // Even with nowhere to go, as the cursor may be out of sight from being pointed at on the way.
        if (scroll.CarriesCursor && !isPointedAt && _cursor >= 0 && _cursor < Count && InSight(_cursor) is var row && row != _cursor)
            carried = _cursor = row;
        if (!hasGone && carried is null)
            return false;
        _heldAt = _cursor;
        return true;
    }

    /// <summary>The nearest row to one that's wholly in sight once the view is there, or where there's no room for a whole one, the one that's there.</summary>
    private int InSight(int row)
    {
        var first = After(Target);
        if (first < Count - 1 && _rows[first].Top < Target && _rows[first + 1].Top + _rows[first + 1].Height <= Target + _window)
            first++;
        var last = first;
        while (last < Count - 1 && _rows[last + 1].Top + _rows[last + 1].Height <= Target + _window)
            last++;
        return Math.Clamp(row, first, last);
    }
}
