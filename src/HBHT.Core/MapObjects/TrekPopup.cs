using HBHT.Plugins;
using HBHT.Core.Ui;

namespace HBHT.Core.MapObjects;

/// <summary>What a trek popup is.</summary>
public enum TrekPopupKind
{
    /// <summary>A message (<c>TextBox_Centered</c>).</summary>
    Message,

    /// <summary>What a trap did (<c>TrapMenu::TakeDamage</c>), a line for each it hurt.</summary>
    Damage,

    /// <summary>A question over choices (<c>WidgetChoiceDia</c>).</summary>
    Choice,
}

/// <summary>
/// A popup over the world in trek, which stops it until closed: a message, which A or B closes, or a
/// choice, where the stick moves the cursor, A chooses and B closes it. What it looks like is a menu's
/// (docs/systems/menus.md#the-popup), which reads it (<see cref="Menus.PopupModel"/>) and never changes it.
/// </summary>
/// <remarks>
/// <para>
/// It differs from the menus' <see cref="MenuOverlay"/> on purpose. Trek has one popup at a time, so there's no stack;
/// <see cref="MapObjectUse"/> closes it and runs what was waiting on it.
/// </para>
/// <para>
/// When it takes presses and when it's gone go by the fades of the pause menu's messages, which a message and the trap's damage are
/// (<c>TextPopup.New</c>, <c>0x80044C80</c>, from <c>MessagePopup.Create</c>, <c>0x80044E34</c>, and <c>TrapMenu.Damage</c>, <c>0x80056430</c>), whatever its menu's own take:
/// 90 a frame (<see cref="PopupFade"/>), but a trek frame at a time, as trek steps its widgets once a frame whatever its ticks
/// (<c>TrekLoop.DrawFrame</c>, <c>0x80020DAC</c>). Made on a press, one is at 90 that frame, then 180 and 255, where
/// it's open and takes presses (<c>WidgetManager.Input</c>, <c>0x800AD2D4</c>); none reaches it, nor trek, before. Closed, it's
/// at 165 and 75 and then freed. The question goes by the same, where 1.0's has no fade (<c>ChoicePopup.Create</c>,
/// <c>0x800457F4</c>, drawn whole from its first frame and gone at the press, <c>ChoicePopup.Close</c>, <c>0x80045640</c>):
/// the user's choice, as every other feathered box fades.
/// </para>
/// </remarks>
public sealed class TrekPopup : IPopup
{
    /// <summary>The trek frame the fade steps by.</summary>
    private readonly FrameGate _frame = new(Cadence.FrameTicks);

    private readonly PopupFade _fade = new(MenuOverlay.MessageStep);

    private TrekPopup(TrekPopupKind kind, string text, int? room = null, IReadOnlyList<string>? choices = null)
    {
        (Kind, Text, Room, Choices) = (kind, text, room, new MenuList<string>(choices ?? []));
        // Made on a press, it steps once before that frame is drawn.
        _fade.Advance();
    }

    /// <summary>Whether it's open, and so takes presses: once it has had the time to fade in.</summary>
    public bool IsOpen => _fade.IsOpen;

    /// <summary>Whether it has been closed.</summary>
    public bool IsClosed => _fade.State is PopupFadeState.Closing or PopupFadeState.Gone;

    /// <summary>Whether it has had the time to fade out after closing.</summary>
    public bool IsGone => _fade.IsGone;

    /// <summary>What it's stepped by (<see cref="MapObjectUse"/>), once it's up.</summary>
    public IMenuClock? Clock { get; internal set; }

    /// <summary>The ticks of that it came up at, and was closed at.</summary>
    public int ShownFrom { get; internal set; }
    public int ClosedFrom { get; private set; }

    /// <summary>Starts it going, a step at once, as the press's frame steps it before it's drawn.</summary>
    internal void Close(int tick)
    {
        ClosedFrom = tick;
        _fade.Close();
        _fade.Advance();
    }

    public TrekPopupKind Kind { get; }

    public string Text { get; }

    /// <summary>The widest its text is to be, in the pixels of the original's screen, or null for as wide as it is.</summary>
    public int? Room { get; }

    /// <summary>A choice's options, with the cursor; empty for a message.</summary>
    public MenuList<string> Choices { get; }

    public PopupAbout About => Kind == TrekPopupKind.Damage ? PopupAbout.Trap : PopupAbout.Anything;

    IReadOnlyList<string> IPopup.Answers => Choices.Rows;

    int IPopup.Cursor => Choices.Cursor;

    /// <summary>A 60 Hz tick, which steps the fade if it's a trek frame's last.</summary>
    internal void Step()
    {
        if (_frame.Tick())
            _fade.Advance();
    }

    /// <summary>A message whose text is no wider than <paramref name="room"/>, 150 for most (<c>TrekTextPopup</c>).</summary>
    public static TrekPopup Message(string text, int room = MenuMessage.MaxWidth) => new(TrekPopupKind.Message, text, room);

    public static TrekPopup Damage(string text) => new(TrekPopupKind.Damage, text);

    public static TrekPopup Choice(string text, int room, IReadOnlyList<string> choices) => new(TrekPopupKind.Choice, text, room, choices);
}
