namespace HBHT.Core.Ui;

/// <summary>An entry of the journal's.</summary>
/// <param name="IsNew">Whether it's the newest, which the journal is being opened on for the first time.</param>
public readonly record struct JournalEntry(string Text, bool IsNew);

/// <summary>
/// The journal (<c>Journal</c>, <c>InitMenu</c> at <c>0x80052228</c> in 1.0), from its opening until it has gone: which entries there are, in order, and which way the player scrolls them. What it looks like, and
/// how far it's scrolled, are its menu's (<see cref="Menus.JournalModel"/>, docs/systems/menus.md#the-journal).
/// </summary>
/// <remarks>
/// The original lists the entries whose flags are set in its table's order; the port in the order they were added
/// (<see cref="Flags.FlagNetwork.JournalOrder"/>), which the user chose.
/// </remarks>
/// <param name="noEntries">What's said when there are none (common line 496).</param>
public sealed class JournalMenu(IReadOnlyList<JournalEntry> entries, string noEntries)
{
    public IReadOnlyList<JournalEntry> Entries => entries;

    public string NoEntries => noEntries;

    private readonly ScrollHold _hold = new();

    /// <summary>The entry that's in sight as it opens: the newest, or the last. 0 with none.</summary>
    public int Start { get; } = entries.Index().FirstOrDefault(e => e.Item.IsNew, (Math.Max(entries.Count - 1, 0), default)).Index;

    /// <summary>Which way the player scrolls it, by the stick or a key: 1 for down, −1 for up, or 0.</summary>
    public int Scrolling => _hold.Way;

    /// <summary>How many ticks it has been stepped for, and the tick it was closed at.</summary>
    public int Ticks { get; private set; }

    public int ClosedFrom { get; private set; }

    /// <summary>How far it has come up, from 0 to 255, as the menus' widgets do (<see cref="WidgetFade"/>). The game waits for it to go by this, whatever its menu looks like.</summary>
    public int Alpha { get; private set; }

    public bool Closing { get; private set; }

    /// <summary>Whether it has gone, after closing.</summary>
    public bool Closed => Closing && Alpha == 0;

    /// <summary>Up or down is pressed, which scrolls it for a moment however soon it's let go.</summary>
    public void Move(int by)
    {
        if (!Closing)
            _hold.Press(by);
    }

    /// <summary>A, B or Start: it goes, back to the tab.</summary>
    public void Close()
    {
        if (Closing)
            return;
        (Closing, ClosedFrom) = (true, Ticks);
        _hold.Stop();
    }

    /// <summary>A 60 Hz tick, with which way is held.</summary>
    public void Step(int held = 0)
    {
        Ticks++;
        Alpha = Closing ? WidgetFade.Out(Alpha) : WidgetFade.In(Alpha);
        if (!Closing)
            _hold.Step(held);
    }
}
