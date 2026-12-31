namespace HBHT.Core.Ui;

/// <summary>
/// Which way the player scrolls a page by up and down (docs/systems/menus.md#a-list-thats-scrolled-freely): the way that's held, and for one that's only tapped, that way for a moment, so that however short a tap is
/// the page goes as far for it.
/// </summary>
public sealed class ScrollHold
{
    /// <summary>The fewest ticks that a press goes on for.</summary>
    public const int LeastTicks = 6;

    private int _held, _pressed, _left;

    /// <summary>1 for down, −1 for up, or 0.</summary>
    public int Way { get; private set; }

    /// <summary>Down is pressed, or up for less than 0. A press that only repeats what's held is nothing new.</summary>
    public void Press(int way)
    {
        if (way != _held)
            (_pressed, _left) = (way, LeastTicks);
    }

    /// <summary>A 60 Hz tick, with which way is held.</summary>
    public void Step(int held)
    {
        // Held one way, it isn't going the other any more.
        if (_left > 0 && (held == 0 || held == _pressed))
            (Way, _left) = (_pressed, _left - 1);
        else
            (Way, _left) = (held, 0);
        _held = held;
    }

    /// <summary>Has it stop, whatever's held.</summary>
    public void Stop() => (Way, _left, _held) = (0, 0, 0);
}
