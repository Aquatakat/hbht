using System.Numerics;
using System.Runtime.CompilerServices;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>A rectangle of what's drawn, in the menu's units, which needn't be whole ones.</summary>
public readonly record struct MenuRect(float Left, float Top, float Right, float Bottom)
{
    public float Width => Right - Left;
    public float Height => Bottom - Top;

    public static MenuRect Of(Ui.ScreenRect r) => new(r.Left, r.Top, r.Right, r.Bottom);

    public MenuRect Within(in MenuRect other) => new(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));
}

/// <summary>What an element that isn't simply drawn where it's laid out has, each of which glides by itself.</summary>
internal enum MenuChannel
{
    // Its place in what it's in, and its size.
    X, Y, Width, Height,
    // The rest are its own.
    ShiftX, ShiftY, Angle, Radius, RadiusDown, Turn, Red, Green, Blue, Alpha, FillRed, FillGreen, FillBlue, FillAlpha, Opacity,
    Count,
}

/// <summary>Where an element comes from as it comes to be there (<see cref="MenuEnter"/>), in the units of the menu. What's null is where it's to be from the first.</summary>
internal readonly record struct MenuEntry(int? X, int? Y, int? Width, int? Height, float? Opacity);

/// <summary>
/// An element that's shifted, turned, tinted, in orbit, or that glides: where it's going, as of the last layout, and where it is now (docs/systems/menus.md#what-moves-without-laying-out).
/// What's in it goes with it.
/// </summary>
/// <param name="above">The nearest it's in, which it goes with.</param>
/// <param name="key">What its row is known by wherever it goes, or null for by its place.</param>
/// <param name="scroller">For what the rows of a list that scrolls are in, what scrolls them.</param>
internal sealed class MenuMover(MenuPlan.Part part, int row, MenuMover? above, object? key = null, MenuScroller? scroller = null)
{
    private MenuMover? _above = above;
    private (float X, float Y) _joined;
    private float? _stoppedAt;

    private const int Count = (int)MenuChannel.Count;

    [InlineArray(Count)]
    private struct Channels<T>
    {
        private T _first;
    }

    /// <summary>What's left of a way to go: how far off it was when it set out, and when that was.</summary>
    private struct Way
    {
        public float Off;
        public double From;
    }

    private Channels<float> _goal;
    private Channels<Way> _ways;
    // What goes by a moving value, which is asked for at each step.
    private List<(MenuChannel Channel, MenuValue<float> Value, MenuSource By)>? _live;
    private (MenuValue<Rgba> Value, MenuSource By)? _liveTint, _liveFill;

    public MenuPlan.Part Part => part;
    public int Row => row;

    /// <summary>Whether all it's in is new, so that it has nowhere to come from.</summary>
    public bool IsNew { get; init; }

    /// <summary>The nearest it's in, which it goes with, or null for none.</summary>
    public MenuMover? Above => _above;

    /// <summary>Whether it's the same element as another, in the same row.</summary>
    public bool IsOf(MenuMover other) => scroller is null && !other.IsScroll && ReferenceEquals(part, other.Part) && IsSameRow(row, key, other.Row, other.Key);
    private object? Key => key;
    private bool IsScroll => scroller is not null;

    /// <summary>Whether two rows are one: by what they're known by, or else by their places.</summary>
    public static bool IsSameRow(int row, object? key, int other, object? otherKey) => key is null && otherKey is null ? row == other : Equals(key, otherKey);

    /// <summary>Whether it is another or is in it.</summary>
    public bool IsWithin(MenuMover other)
    {
        for (var at = this; at is not null; at = at._above)
        {
            if (at == other)
                return true;
        }
        return false;
    }

    /// <summary>For an element that changes, how much of it there is, how far it has slid, and whether it's gone (<see cref="MenuChanger"/>).</summary>
    public float Share { get; set; } = 1;
    public float SlideX { get; set; }
    public float SlideY { get; set; }
    public bool IsGone { get; set; }

    /// <summary>Has it go with another from now on, so far from where it was laid out.</summary>
    public void JoinTo(MenuMover? other, int x, int y) => (_above, _joined) = (other, (x, y));

    /// <summary>Has a list's rows stay where they are, as the list goes on to show others.</summary>
    public void StopScrolling(int tick) => _stoppedAt ??= scroller?.At(tick, out _);

    /// <summary>How far from where they're laid out it and all in it are now.</summary>
    public float Dx { get; private set; }
    public float Dy { get; private set; }

    /// <summary>How much larger than it's laid out it is itself.</summary>
    public float WiderBy { get; private set; }
    public float TallerBy { get; private set; }

    /// <summary>Whether it and all in it are drawn as one picture (<see cref="MenuGroup"/>), and whether it's in one that is, or is that itself.</summary>
    public bool IsGroup { get; } = part.Element.Group && above is not { IsInGroup: true };
    public bool IsInGroup => IsGroup || _above is { IsInGroup: true };

    /// <summary>How solid it is, by its own opacity and those of the movers it's in, up to the picture it's in one of.</summary>
    public float Opacity { get; private set; } = 1;

    /// <summary>How solid that makes what's in it, which on a picture of its own is wholly.</summary>
    public float Within => IsGroup ? 1 : Opacity;

    /// <summary>How solid it is on the screen, whatever pictures it's in.</summary>
    public float Shown { get; private set; } = 1;

    /// <summary>How far its picture is turned, in degrees clockwise.</summary>
    public float Turn { get; private set; }

    /// <summary>What its picture is multiplied by, from 0 to 255, and what its box is filled with, for one that has a colour of its own.</summary>
    public Vector4 Tint { get; private set; }
    public Vector4 Fill { get; private set; }

    /// <summary>Where it comes from as it comes to be there, or null for nowhere.</summary>
    public MenuEntry? Entry { get; init; }

    /// <summary>Whether any of it goes by a moving value, so that it has to be looked at again at every step.</summary>
    public bool IsLive => _live is not null || _liveTint is not null || _liveFill is not null;

    /// <summary>Where a part of it is to be.</summary>
    public void Go(MenuChannel channel, float to) => _goal[(int)channel] = to;

    /// <summary>Has a part of it go by a moving value.</summary>
    /// <param name="by">What that is, which what binds it, in a part, may know by another name.</param>
    public void Follow(MenuChannel channel, MenuValue<float> value, MenuSource by) => (_live ??= []).Add((channel, value, by));

    /// <param name="first">The red of the tint's or the fill's.</param>
    public void Go(MenuChannel first, Vector4 colour)
    {
        for (var i = 0; i < 4; i++)
            _goal[(int)first + i] = colour[i];
    }

    public void Follow(MenuChannel first, MenuValue<Rgba> colour, MenuSource by)
    {
        if (first == MenuChannel.Red)
            _liveTint = (colour, by);
        else
            _liveFill = (colour, by);
    }

    /// <summary>Sets out for where it's to be from where it's said to come from, as it has only just come to be there.</summary>
    public void SetOut(int from)
    {
        if (Entry is not { } entry || part.Element.Glide <= 0)
            return;
        From(MenuChannel.X, entry.X);
        From(MenuChannel.Y, entry.Y);
        From(MenuChannel.Width, entry.Width);
        From(MenuChannel.Height, entry.Height);
        if (!IsFollowing(MenuChannel.Opacity))
            From(MenuChannel.Opacity, entry.Opacity);

        void From(MenuChannel channel, float? start)
        {
            if (start is { } at)
                _ways[(int)channel] = new Way { Off = MenuBinding.Finite(at - _goal[(int)channel]), From = from };
        }
    }

    /// <summary>Sets out for where it's to be from where the same element was. Turned back to where it set out from, it goes as fast as it was going; sent anywhere else, it takes its whole time.</summary>
    /// <param name="was">The element as the last layout had it.</param>
    /// <param name="from">The tick it sets out at.</param>
    /// <param name="isPlaced">Whether a new place or size is somewhere to go. It isn't where the screen is another size: it goes on then as far off as it was.</param>
    /// <param name="isSeen">Whether it was there to be seen. If not, what's to be elsewhere is there at once.</param>
    public void SetOut(MenuMover was, int from, bool isPlaced, bool isSeen)
    {
        for (var i = 0; i < Count; i++)
        {
            if (_goal[i] == was._goal[i] || i <= (int)MenuChannel.Height && !isPlaced)
                _ways[i] = was._ways[i];
            else if (!isSeen || IsFollowing((MenuChannel)i))
                continue;
            else if (was._ways[i].Off != 0 && IsBack(_goal[i] - was._goal[i], was._ways[i].Off) && from - was._ways[i].From is var gone && gone < part.Element.Glide)
                _ways[i] = new Way { Off = -was._ways[i].Off, From = from - MenuEasing.Back(EaseOf(i), Math.Max(gone, 0), part.Element.Glide) };
            else
                _ways[i] = new Way { Off = MenuBinding.Finite(was._goal[i] + was.Left(i, from) - _goal[i]), From = from };
        }
    }

    /// <summary>Whether going so far on is going back to where a way so far off began.</summary>
    internal static bool IsBack(float on, float off) => Math.Abs(on - off) < 0.001f;

    private bool IsFollowing(MenuChannel channel) => channel is >= MenuChannel.Red and <= MenuChannel.Alpha ? _liveTint is not null
        : channel is >= MenuChannel.FillRed and <= MenuChannel.FillAlpha ? _liveFill is not null : _live?.Exists(l => l.Channel == channel) == true;

    /// <summary>How far off a part of it still is at a tick: less by its ease from when it set out, and nothing once its glide is over.</summary>
    private float Left(int channel, int tick)
    {
        var way = _ways[channel];
        if (way.Off == 0)
            return 0;
        return MenuEasing.Left(EaseOf(channel), way.Off, tick - way.From, part.Element.Glide);
    }

    private MenuEase EaseOf(int channel) => (part.Element.EaseBy is not { } by ? null : (MenuChannel)channel switch
    {
        MenuChannel.X => by.X,
        MenuChannel.Y => by.Y,
        MenuChannel.Width => by.Width,
        MenuChannel.Height => by.Height,
        _ => null,
    }) ?? part.Element.Ease;

    /// <summary>Works out where it is at a tick, once what it's in has been. Whether it's still on its way anywhere.</summary>
    /// <param name="onLines">Whether a list scrolls by whole units.</param>
    public bool Step(MenuMoving moving, int tick, bool onLines)
    {
        if (scroller is not null)
        {
            var isScrolling = false;
            var down = _stoppedAt ?? scroller.At(tick, out isScrolling);
            (Dx, Dy) = (_above?.Dx ?? 0, (_above?.Dy ?? 0) - (onLines ? MathF.Round(down) : down));
            (Opacity, Shown) = (_above?.Within ?? 1, _above?.Shown ?? 1);
            return isScrolling;
        }
        if (_live is not null)
        {
            foreach (var (channel, value, by) in _live)
                Go(channel, moving.At(value, by));
        }
        if (_liveTint is var (tint, tinted))
            Go(MenuChannel.Red, moving.At(tint, tinted));
        if (_liveFill is var (fill, filled))
            Go(MenuChannel.FillRed, moving.At(fill, filled));
        Channels<float> left = default;
        var isGliding = false;
        for (var i = 0; i < Count; i++)
            isGliding |= (left[i] = Left(i, tick)) != 0;
        var (x, y) = (left[(int)MenuChannel.X] + Now(ref left, MenuChannel.ShiftX), left[(int)MenuChannel.Y] + Now(ref left, MenuChannel.ShiftY));
        var (wider, taller) = (left[(int)MenuChannel.Width], left[(int)MenuChannel.Height]);
        if (part.Element.Snap)
            (x, y, wider, taller) = (Down(x), Down(y), Down(wider), Down(taller));
        if (part.Element.Orbit is not null)
        {
            var (sin, cos) = MathF.SinCos(Now(ref left, MenuChannel.Angle) * (MathF.PI / 180));
            var (across, down) = (Now(ref left, MenuChannel.Radius) * sin, -Now(ref left, MenuChannel.RadiusDown) * cos);
            (x, y) = part.Element.Snap ? (x + Inward(across), y + Inward(down)) : (x + across, y + down);
        }
        (Dx, Dy) = ((_above?.Dx ?? 0) + x + SlideX + _joined.X, (_above?.Dy ?? 0) + y + SlideY + _joined.Y);
        (WiderBy, TallerBy) = (wider, taller);
        var own = Share * Math.Clamp(Now(ref left, MenuChannel.Opacity), 0, 1);
        (Opacity, Shown) = ((_above?.Within ?? 1) * own, (_above?.Shown ?? 1) * own);
        Turn = Now(ref left, MenuChannel.Turn);
        Tint = Colour(ref left, MenuChannel.Red);
        if (part.Element.Fill is not null)
            Fill = Colour(ref left, MenuChannel.FillRed);
        return isGliding;

        // As near a whole one as what it was worked out from comes is that one.
        static float Down(float at) => MathF.Floor(at + 0.001f);
        static float Inward(float at) => MathF.Truncate(at + MathF.CopySign(0.00002f, at));
    }

    private Vector4 Colour(ref Channels<float> left, MenuChannel first) => new(Now(ref left, first), Now(ref left, first + 1), Now(ref left, first + 2), Now(ref left, first + 3));

    private float Now(ref Channels<float> left, MenuChannel channel) => _goal[(int)channel] + left[(int)channel];
}
