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
    ShiftX, ShiftY, Angle, Radius, RadiusDown, Turn, Red, Green, Blue, Alpha, Opacity,
    Count,
}

/// <summary>
/// An element that's shifted, turned, tinted, in orbit, or that glides: where it's going, as of the last layout, and where it is now (docs/systems/menus.md#what-moves-without-laying-out).
/// What's in it goes with it.
/// </summary>
/// <param name="above">The nearest it's in, which it goes with.</param>
internal sealed class MenuMover(MenuPlan.Part part, int row, MenuMover? above)
{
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
        public int From;
    }

    private Channels<float> _goal;
    private Channels<Way> _ways;
    // What goes by a moving value, which is asked for at each step.
    private List<(MenuChannel Channel, MenuValue<float> Value, string By)>? _live;
    private (MenuValue<Rgba> Value, string By)? _liveTint;

    public MenuPlan.Part Part => part;
    public int Row => row;

    /// <summary>How far from where they're laid out it and all in it are now.</summary>
    public float Dx { get; private set; }
    public float Dy { get; private set; }

    /// <summary>How much larger than it's laid out it is itself.</summary>
    public float WiderBy { get; private set; }
    public float TallerBy { get; private set; }

    /// <summary>Whether it and all in it are drawn as one picture (<see cref="MenuGroup"/>), and whether it's in one that is, or is that itself.</summary>
    public bool IsGroup { get; } = part.Element.Group && above is not { IsInGroup: true };
    public bool IsInGroup => IsGroup || above is { IsInGroup: true };

    /// <summary>How solid it is, by its own opacity and those of the movers it's in, up to the picture it's in one of.</summary>
    public float Opacity { get; private set; } = 1;

    /// <summary>How solid that makes what's in it, which on a picture of its own is wholly.</summary>
    public float Within => IsGroup ? 1 : Opacity;

    /// <summary>How solid it is on the screen, whatever pictures it's in.</summary>
    public float Shown { get; private set; } = 1;

    /// <summary>How far its picture is turned, in degrees clockwise.</summary>
    public float Turn { get; private set; }

    /// <summary>What its picture is multiplied by, from 0 to 255.</summary>
    public Vector4 Tint { get; private set; }

    /// <summary>Whether any of it goes by a moving value, so that it has to be looked at again at every step.</summary>
    public bool IsLive => _live is not null || _liveTint is not null;

    /// <summary>Where a part of it is to be.</summary>
    public void Go(MenuChannel channel, float to) => _goal[(int)channel] = to;

    /// <summary>Has a part of it go by a moving value.</summary>
    /// <param name="by">What that's called in the model, which what binds it, in a part, may know by another name.</param>
    public void Follow(MenuChannel channel, MenuValue<float> value, string by) => (_live ??= []).Add((channel, value, by));

    public void Go(Vector4 tint)
    {
        for (var i = 0; i < 4; i++)
            _goal[(int)MenuChannel.Red + i] = tint[i];
    }

    public void Follow(MenuValue<Rgba> tint, string by) => _liveTint = (tint, by);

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
                _ways[i] = new Way { Off = -was._ways[i].Off, From = from - part.Element.Glide + Math.Max(gone, 0) };
            else
                _ways[i] = new Way { Off = MenuBinding.Finite(was._goal[i] + was.Left(i, from) - _goal[i]), From = from };
        }
    }

    /// <summary>Whether going so far on is going back to where a way so far off began.</summary>
    internal static bool IsBack(float on, float off) => Math.Abs(on - off) < 0.001f;

    private bool IsFollowing(MenuChannel channel) => channel is >= MenuChannel.Red and <= MenuChannel.Alpha ? _liveTint is not null : _live?.Exists(l => l.Channel == channel) == true;

    /// <summary>How far off a part of it still is at a tick: evenly less from when it set out, and nothing once its glide is over.</summary>
    private float Left(int channel, int tick)
    {
        var way = _ways[channel];
        if (way.Off == 0)
            return 0;
        var (gone, glide) = (tick - way.From, part.Element.Glide);
        return gone >= glide ? 0 : gone <= 0 ? way.Off : way.Off * (glide - gone) / glide;
    }

    /// <summary>Works out where it is at a tick, once what it's in has been. Whether it's still on its way anywhere.</summary>
    public bool Step(IMenuModel model, int tick)
    {
        if (_live is not null)
        {
            foreach (var (channel, value, by) in _live)
                Go(channel, MenuBinding.At(value, model.Moving(by)));
        }
        if (_liveTint is var (tint, tinted))
            Go(MenuBinding.At(tint, model.Moving(tinted)));
        Channels<float> left = default;
        var isGliding = false;
        for (var i = 0; i < Count; i++)
            isGliding |= (left[i] = Left(i, tick)) != 0;
        var (x, y) = (left[(int)MenuChannel.X] + Now(ref left, MenuChannel.ShiftX), left[(int)MenuChannel.Y] + Now(ref left, MenuChannel.ShiftY));
        if (part.Element.Orbit is not null)
        {
            var (sin, cos) = MathF.SinCos(Now(ref left, MenuChannel.Angle) * (MathF.PI / 180));
            (x, y) = (x + Now(ref left, MenuChannel.Radius) * sin, y - Now(ref left, MenuChannel.RadiusDown) * cos);
        }
        (Dx, Dy) = ((above?.Dx ?? 0) + x, (above?.Dy ?? 0) + y);
        (WiderBy, TallerBy) = (left[(int)MenuChannel.Width], left[(int)MenuChannel.Height]);
        var own = Math.Clamp(Now(ref left, MenuChannel.Opacity), 0, 1);
        (Opacity, Shown) = ((above?.Within ?? 1) * own, (above?.Shown ?? 1) * own);
        Turn = Now(ref left, MenuChannel.Turn);
        Tint = new(Now(ref left, MenuChannel.Red), Now(ref left, MenuChannel.Green), Now(ref left, MenuChannel.Blue), Now(ref left, MenuChannel.Alpha));
        return isGliding;
    }

    private float Now(ref Channels<float> left, MenuChannel channel) => _goal[(int)channel] + left[(int)channel];
}
