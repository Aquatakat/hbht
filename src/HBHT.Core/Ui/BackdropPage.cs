using HBHT.Core.Scripts;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>
/// A backdrop's or the help menu's page (<c>Backdrop.Widgets</c> <c>0x80046db8</c>, <c>Backdrop.Node</c> <c>0x80047e14</c> in 1.0), from its opening until it has gone: a node's text, its choices and which of those the
/// cursor is on. Each node's text replaces the last, with no paging. What it looks like is its menu's (<see cref="Menus.BackdropModel"/>, docs/systems/menus.md#books-and-help), over the look that its backdrop's record has.
/// </summary>
/// <remarks>The port fades the page in and out, as the journal does, which the original doesn't: its page appears and goes at once. The user chose it.</remarks>
/// <param name="look">The backdrop that its script names (<see cref="ScriptRecord.Backdrop"/>), or null where there's none, which validation refuses.</param>
/// <param name="isHelp">Whether it's the help menu's.</param>
public sealed class BackdropPage(BackdropRecord? look, bool isHelp = false)
{
    public BackdropRecord? Look => look;

    public bool IsHelp => isHelp;

    /// <summary>What it shows, or null before the first node.</summary>
    public ScriptPage? Shown { get; private set; }

    /// <summary>The choice the cursor is on.</summary>
    public int Highlight { get; private set; }

    /// <summary>Goes up with every change to what it shows, from 0 before the first node.</summary>
    public int Version { get; private set; }

    /// <summary>How many ticks it has been stepped for, and the tick it was closed at.</summary>
    public int Ticks { get; private set; }

    public int ClosedFrom { get; private set; }

    /// <summary>How far it has come up, from 0 to 255, as the menus' widgets do (<see cref="WidgetFade"/>). The game waits for it to go by this, whatever its menu looks like.</summary>
    public int Alpha { get; private set; }

    public bool Closing { get; private set; }

    /// <summary>Whether it has gone, after closing.</summary>
    public bool Closed => Closing && Alpha == 0;

    /// <summary>Shows a node's text and choices, with the cursor on the first.</summary>
    public void Show(ScriptPage page) => (Shown, Highlight, Version) = (page, 0, Version + 1);

    /// <summary>Moves the cursor, which wraps from the last choice to the first and back.</summary>
    public void MoveCursor(int by)
    {
        if (by != 0 && Shown is { Choices.Count: > 0 and var count })
            (Highlight, Version) = (((Highlight + by) % count + count) % count, Version + 1);
    }

    /// <summary>The page goes, as the script ends.</summary>
    public void Close()
    {
        if (!Closing)
            (Closing, ClosedFrom) = (true, Ticks);
    }

    /// <summary>A 60 Hz tick.</summary>
    public void Step()
    {
        Ticks++;
        Alpha = Closing ? WidgetFade.Out(Alpha) : WidgetFade.In(Alpha);
    }
}
