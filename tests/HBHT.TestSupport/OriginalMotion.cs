using HBHT.Core;
using HBHT.Plugins.Records;

namespace HBHT.TestSupport;

/// <summary>
/// The menu's tweens (<c>Tween.CreateShort</c> at <c>0x800cc880</c>, <c>Tween.CreateByte</c> <c>0x800ccb88</c> in 1.0): a
/// value moved from where it is to an end over so many frames, a step a frame, on a curve, and truncated to a
/// whole number each step. These are the curves, which a menu's <c>ease</c> is held to.
/// </summary>
public static class MenuTween
{
    /// <summary>
    /// The share of the way a tween has gone after <paramref name="frame"/> of <paramref name="frames"/>, on its curve
    /// (<c>Tween.SineInOut</c>, <c>0x800e6590</c>): 0.5 × sin(π t − π/2) + 0.5, which starts and ends slowly.
    /// </summary>
    public static float Ease(int frame, int frames)
    {
        var t = Math.Clamp((float)frame / frames, 0, 1);
        return 0.5f * MathF.Sin(MathF.PI * t - MathF.PI / 2) + 0.5f;
    }

    /// <summary>
    /// The share of the way a tween on the ease-out curve has gone (<c>MenuTween.EaseOut</c>, <c>0x800e65c0</c>):
    /// sin(π t / 2), which starts quickly and ends slowly.
    /// </summary>
    public static float EaseOut(int frame, int frames) => MathF.Sin(MathF.PI / 2 * Math.Clamp((float)frame / frames, 0, 1));

    /// <summary>A value that far from <paramref name="from"/> to <paramref name="to"/>, truncated as the original's are.</summary>
    public static int Value(int from, int to, float ease) => (int)(from + (to - from) * ease);
}

/// <summary>
/// A cursor's pulse (<c>WidgetFastScrollMenu.Step</c>, <c>WidgetScrollMenu.Step</c>): a step a frame from 0 up
/// to its top, <see cref="Frames"/> − 1 for a scroll menu's, and back, and the colour that far from one colour
/// toward another, by whole steps of a 20th of the way (or the pulse's period's), rounded toward zero. The menus' widgets step at 60 frames a second, so by
/// default a step is a tick: 38 ticks a cycle, 1.6 cycles a second. What a menu's look pulses by is held to it.
/// </summary>
/// <param name="ticksPerStep">The ticks a step takes: a tick by default, at the menus' 60, or a 30 fps frame in trek.</param>
/// <param name="frames">The period, which the colour moves a whole share of a step: 20, or 15 for the save screen's actions.</param>
/// <param name="top">The step it turns back at: <paramref name="frames"/> − 1 for a scroll menu's, or the period itself for the menus that test it before stepping.</param>
/// <param name="start">The step it starts at, rising.</param>
public sealed class WidgetPulse(int ticksPerStep = Cadence.MenuFrameTicks, int frames = WidgetPulse.Frames, int? top = null, int start = 0)
{
    public const int Frames = 20;

    private readonly int _top = top ?? frames - 1;
    private readonly int _start = start;
    private readonly FrameGate _gate = new(ticksPerStep);
    private int _step = start, _sign = 1;

    /// <summary>Starts again from the first colour, as a new popup's does.</summary>
    public void Reset()
    {
        _gate.Reset();
        Restart();
    }

    /// <summary>Starts again from the first colour, but keeps the ticks toward the next step: the frame isn't the pulse's to restart.</summary>
    public void Restart() => (_step, _sign) = (_start, 1);

    /// <summary>Steps by a 60 Hz tick: a step each frame.</summary>
    public void Step()
    {
        if (!_gate.Tick())
            return;
        _step += _sign;
        if (_step == 0 || _step >= _top)
            _sign = -_sign;
    }

    /// <summary>The colour now, from <paramref name="from"/> toward <paramref name="to"/>.</summary>
    public Rgba Now(Rgba from, Rgba to) => new(Blend(from.R, to.R), Blend(from.G, to.G), Blend(from.B, to.B), Blend(from.A, to.A));

    private byte Blend(byte from, byte to) => (byte)(from + (to - from) / frames * _step);
}
