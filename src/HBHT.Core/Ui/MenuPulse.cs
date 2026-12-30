using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>
/// A cursor's pulse (<c>WidgetFastScrollMenu.Step</c>, <c>WidgetScrollMenu.Step</c>): a step a frame from 0 up
/// to its top, <see cref="Frames"/> − 1 for a scroll menu's, and back, and the colour that far from one colour
/// toward another, by whole steps of a 20th of the way (or the pulse's period's), rounded toward zero. The menus' widgets step at 60 frames a second, so by
/// default a step is a tick: 38 ticks a cycle, 1.6 cycles a second.
/// </summary>
/// <param name="ticksPerStep">The ticks a step takes: a tick by default, at the menus' 60, or a 30 fps frame in trek.</param>
/// <param name="frames">The period, which the colour moves a whole share of a step: 20, or 15 for the save screen's actions.</param>
/// <param name="top">The step it turns back at: <paramref name="frames"/> − 1 for a scroll menu's, or the period itself for the menus that test it before stepping.</param>
/// <param name="start">The step it starts at, rising.</param>
public sealed class MenuPulse(int ticksPerStep = Cadence.MenuFrameTicks, int frames = MenuPulse.Frames, int? top = null, int start = 0)
{
    public const int Frames = 20;

    /// <summary>A scroll menu's own colours, which popups' choices pulse between (<c>WidgetScrollMenu</c>'s defaults).</summary>
    public static readonly Rgba ScrollFrom = new(100, 100, 100, 100), ScrollTo = new(255, 255, 255, 255);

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

    private byte Blend(byte from, byte to) => Blend(from, to, frames, _step);

    private static byte Blend(byte from, byte to, int frames, int step) => (byte)(from + (to - from) / frames * step);

    /// <summary>
    /// The colour at a tick of a pulse that started over at an earlier one, for one that's worked out rather than stepped: a step comes every so many ticks from tick 0, whenever
    /// it started over, as <see cref="Restart"/> has it.
    /// </summary>
    public static Rgba At(int tick, int startedFrom, int ticksPerStep, int frames, Rgba from, Rgba to)
    {
        (ticksPerStep, frames) = (Math.Max(ticksPerStep, 1), Math.Max(frames, 2));
        var top = frames - 1;
        var steps = Math.Max(tick / ticksPerStep - startedFrom / ticksPerStep, 0) % (2 * top);
        var step = steps <= top ? steps : 2 * top - steps;
        return new(Blend(from.R, to.R, frames, step), Blend(from.G, to.G, frames, step), Blend(from.B, to.B, frames, step), Blend(from.A, to.A, frames, step));
    }
}
