using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>Which of a <see cref="MenuOverlay"/>'s popups is the newest, and so takes the presses.</summary>
public enum MenuPopupLayer
{
    /// <summary>A message, over everything (<see cref="MenuMessage"/>).</summary>
    Message,

    /// <summary>The help on the parchment (<c>WidgetMenuPrompt</c>).</summary>
    Help,

    /// <summary>A question over choices (<see cref="MenuChoice"/>).</summary>
    Choice,

    /// <summary>C-down's details (<see cref="DetailsPane"/>), which take the presses and do nothing with them.</summary>
    Details,
}

/// <summary>
/// The popups a menu has open over its state: a message, the help, a question over choices and C-down's details, which
/// the Party tab, the loot and shop window, the training window, the World tab and the save screens each keep.
/// As the original's widget handler does, it gives input to the newest widget only (<c>WidgetManager.Input</c>,
/// <c>0x800ad2d4</c>; see <see cref="PopupFade"/>): the menu asks <see cref="Top"/> what takes the presses, closes that
/// one, and what was under it takes them next.
/// </summary>
/// <remarks>
/// <para>
/// The layers are in the order the menus have always handled them, newest first: <see cref="Message"/>,
/// <see cref="Help"/>, <see cref="Choice"/>, then the <see cref="Details"/>. A menu shows one at a time in practice,
/// since what opens a popup waits for <see cref="HasPopup"/> to clear; the order says which takes a press if two were up.
/// A menu's own popups, such as the loot window's drop question (<see cref="BarterConfirm"/>) or the Party tab's crafting
/// popup, stay with it, and count in its own <c>HasPopup</c>.
/// </para>
/// <para>
/// What a message and a question look like is a menu's that's a record (docs/systems/menus.md#the-popup), as trek's popups' is, which is told of the one that's up (<see cref="Popup"/>). It fades by itself: a
/// message takes no press till its own fade here is over, and a question does at once.
/// </para>
/// </remarks>
public sealed class MenuOverlay
{
    private readonly MenuClock? _own;
    private readonly IMenuClock _clock;
    private MenuPopup? _message, _question;

    /// <param name="clock">What its popups go by, or null for one it steps itself. One that's gone before its last popup has needs one that isn't.</param>
    public MenuOverlay(IMenuClock? clock = null)
    {
        _clock = clock ?? (_own = new MenuClock());
        Details = new DetailsPane(_clock);
    }

    /// <summary>What its popups go by.</summary>
    public IMenuClock Clock => _clock;

    /// <summary>The message or the question that's up, for its menu: the newest that hasn't been closed, or null.</summary>
    public IPopup? Popup => _message is { IsClosed: false } ? _message : _question is { IsClosed: false } ? _question : null;

    /// <summary>A message over everything, which a press closes, up while it fades in and out (<see cref="MessageFade"/>).</summary>
    public MenuMessage? Message { get; private set; }

    /// <summary>
    /// How much a message's alpha changes a frame, in and out (<c>TextPopup.FadeIn</c>, <c>0x80044B80</c>, and
    /// <c>FadeOut</c>, <c>0x80044BF4</c>): from 0 it's drawn at 90, 180 and 255, where it's open; closing, at 165 and 75, and
    /// then it's freed under 91 before it's drawn at 0.
    /// </summary>
    public const int MessageStep = 90;

    /// <summary>
    /// The message's fade, null with none up. It takes no press until it's open, and none while it fades out, which nothing
    /// under it takes either: input goes to the newest widget, and only once it's open (<c>WidgetManager.Input</c>,
    /// <c>0x800AD2D4</c>).
    /// </summary>
    public PopupFade? MessageFade { get; private set; }

    /// <summary>The help on the parchment, which a press closes.</summary>
    public string? Help { get; private set; }

    /// <summary>How many times there has been any.</summary>
    public int Helps { get; private set; }

    /// <summary>A question over choices, which the menu answers.</summary>
    public MenuChoice? Choice { get; private set; }

    /// <summary>C-down's details of the row the menu points at, which fade as popups do (<see cref="PopupFade"/>).</summary>
    public DetailsPane Details { get; }

    /// <summary>The popup that takes the presses, the newest, or null if none is up.</summary>
    public MenuPopupLayer? Top =>
        Message is not null ? MenuPopupLayer.Message
        : Help is not null ? MenuPopupLayer.Help
        : Choice is not null ? MenuPopupLayer.Choice
        : Details.Showing ? MenuPopupLayer.Details
        : null;

    /// <summary>Whether a popup or the details are taking the presses, fading or not.</summary>
    public bool HasPopup => Top is not null;

    /// <summary>Puts a message up, over what is open, fading in.</summary>
    public void Say(MenuMessage message)
    {
        Message = message;
        MessageFade = new PopupFade(MessageStep);
        _message = new MenuPopup(_clock, message.Text, message.About == PopupAbout.MustTake ? MenuMessage.MustTakeWidth : MenuMessage.MaxWidth, message.About, []);
    }

    /// <summary>Puts a message of the usual shape up.</summary>
    public void Say(string text) => Say(new MenuMessage(text));

    /// <summary>Whether the message is up and open, so a press closes it.</summary>
    public bool MessageOpen => MessageFade?.IsOpen == true;

    /// <summary>Puts the help up.</summary>
    public void ShowHelp(string text) => (Help, Helps) = (text, Helps + 1);

    /// <summary>Puts a question up. 1.0's is there whole at once and gone at the press; the port's fades, the user's choice, as every other feathered box does, and takes presses as it does.</summary>
    public void Ask(MenuChoice choice)
    {
        Choice = choice;
        _question = new MenuPopup(_clock, choice.Text, MenuMessage.MaxWidth, choice.About, choice.Choices.Rows, () => choice.Choices.Cursor);
    }

    /// <summary>
    /// A press on the message: it fades out if it's open (<c>TextPopup.Close</c>, <c>0x80044C5C</c>), and does nothing while it
    /// fades. True if there was one, which takes the press either way.
    /// </summary>
    public bool CloseMessage()
    {
        if (Message is null)
            return false;
        if (MessageOpen)
        {
            MessageFade!.Close();
            _message!.Close();
        }
        return true;
    }

    /// <summary>Closes the help. True if there was one.</summary>
    public bool CloseHelp()
    {
        if (Help is null)
            return false;
        Help = null;
        return true;
    }

    /// <summary>Closes the message, else the help: the layers a press closes outright. True if one closed.</summary>
    public bool Dismiss() => CloseMessage() || CloseHelp();

    /// <summary>Takes the question down, answered or not. What was under it takes the presses at once.</summary>
    public void CloseChoice()
    {
        Choice = null;
        _question?.Close();
    }

    /// <summary>Moves the question's cursor, if it's the popup that takes the presses. True if it was.</summary>
    public bool MoveCursor(int by)
    {
        if (Top != MenuPopupLayer.Choice)
            return false;
        Choice!.Choices.Move(by);
        return true;
    }

    /// <summary>C-down pressed: opens the details, if there are any to show and they aren't showing already.</summary>
    public void PressDetails(MenuDetails? details) => Details.Press(details);

    /// <summary>C-down let go: the details fade out once they're open.</summary>
    public void ReleaseDetails() => Details.Release();

    /// <summary>Steps the message's fade and the details' by a tick.</summary>
    public void Step()
    {
        _own?.Step();
        Details.Advance();
        MessageFade?.Advance();
        if (MessageFade?.IsGone == true)
            (Message, MessageFade) = (null, null);
    }
}
