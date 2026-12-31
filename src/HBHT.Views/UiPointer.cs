using HBHT.Core.Ui;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// The mouse in the menus (docs/systems/ui.md#input): a left click takes what's under it, which a view does by putting the cursor there and
/// pressing A through its host, so the click does just what A would, sounds and all; the wheel scrolls the view under it.
/// </summary>
public static class UiPointer
{
    /// <summary>
    /// The host's press, which sends a press from the pointer to whatever takes the controls' presses: the runtime's session,
    /// or the editor's window panel. Null while nothing would take one.
    /// </summary>
    public static Action<MenuAction>? Host { get; set; }

    /// <summary>
    /// The host's way to show a member a click on a small portrait picked, so far round the party from the one shown, in one
    /// change: the runtime's session (<c>GameSession.ShowMember</c>), or the editor's window.
    /// </summary>
    public static Action<int>? MemberHost { get; set; }

    /// <summary>
    /// The host's way to put a cursor on what the pointer is on (<see cref="Pointed"/>): the runtime's session
    /// (<c>GameSession.Point</c>), whose tape keeps it, or the editor's window. A view hit-tests and says what's there, and never moves a
    /// cursor itself. Returns whether it was there.
    /// </summary>
    public static Func<Pointed, int, bool>? PointHost { get; set; }

    /// <summary>
    /// The host's way to ask for what an element of a menu says as it's pressed (docs/systems/menus.md#what-a-menu-asks-for), with its number: the runtime's session (<c>GameSession.Ask</c>), or the
    /// editor's window.
    /// </summary>
    public static Action<MenuKind, string, int>? AskHost { get; set; }

    /// <summary>
    /// Whether the mouse is being used, so the menus show what only it needs, such as the arrows that step a list by a click:
    /// from the mouse's moving or a button of it until a controller's button or stick is. The keyboard leaves it, since it's
    /// played beside the mouse.
    /// </summary>
    public static bool InUse { get; set; }

    /// <summary>Whether the host keeps <see cref="InUse"/> itself, as the game does by the menus' events; else the views do by their own.</summary>
    public static bool HostTracks { get; set; }

    /// <summary>Keeps <see cref="InUse"/> by an event, whatever takes it.</summary>
    public static void Track(InputEvent e)
    {
        if (e is InputEventMouseMotion or InputEventMouseButton)
            InUse = true;
        else if (e is InputEventJoypadButton { Pressed: true } or InputEventJoypadMotion { AxisValue: > 0.5f or < -0.5f })
            InUse = false;
    }

    /// <summary>
    /// Whether the motion event last watched (<see cref="Watch"/>) left the pointer where it was, so it isn't the hand's and
    /// hovers nothing. Godot sends a motion event with the pointer where it lies whenever what's under it may have changed, a
    /// menu redrawn after a press among them, and a mouse at rest shakes a pixel: hovering by either gave the cursor back to the
    /// row a resting mouse lay over each time the keys or a controller moved it.
    /// </summary>
    public static bool Still { get; private set; }

    /// <summary>How far, in the window's pixels, the pointer must go from where a key or a controller's press found it to hover again.</summary>
    public const float RestSlack = 4;

    private static Vector2? _at;
    private static Vector2? _rested;

    /// <summary>
    /// Keeps <see cref="Still"/> by an event, before a view takes it: a motion event that leaves the pointer where the last one
    /// did is still, and so is one within <see cref="RestSlack"/> of where a key's or a controller's press found the pointer,
    /// until the mouse leaves that or presses a button.
    /// </summary>
    public static void Watch(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseMotion motion:
                var at = motion.GlobalPosition;
                if (_rested is { } rest && at.DistanceTo(rest) > RestSlack)
                    _rested = null;
                Still = _rested is not null || at == _at;
                _at = at;
                break;
            case InputEventMouseButton:
                _rested = null;
                Still = false;
                break;
            case InputEventKey { Pressed: true } or InputEventJoypadButton { Pressed: true }
                or InputEventJoypadMotion { AxisValue: > 0.5f or < -0.5f }:
                _rested = _at;
                break;
        }
    }

    /// <summary>Whether an event is the left button going down.</summary>
    public static bool Clicked(InputEvent e) => e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left };

    /// <summary>The wheel's turn in an event, a row up (−1) or down (1), or 0 if it isn't one.</summary>
    public static int Wheel(InputEvent e) => e switch
    {
        InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } => -1,
        InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } => 1,
        _ => 0,
    };

    /// <summary>Presses a button through the host, as a key bound to it would.</summary>
    public static void Press(MenuAction action) => Host?.Invoke(action);

    /// <summary>Puts the cursor on what the pointer is on, or turns the wheel over it, through the host. Whether it was there, or the wheel moved the list.</summary>
    public static bool Point(Pointed on, int at) => PointHost?.Invoke(on, at) ?? false;

    /// <summary>Asks for a menu's command, through the host.</summary>
    public static void Ask(MenuKind menu, string command, int number) => AskHost?.Invoke(menu, command, number);

    /// <summary>Shows the member so far round the party from the one shown, through the host.</summary>
    public static void ShowMember(int steps) => MemberHost?.Invoke(steps);

    /// <summary>
    /// Which way a click on a point of a pause tab's frame changes tab by where it is, if it does: on the tab beside it, beyond
    /// the frame's sides on a wider screen, from the scroll's top to its foot.
    /// </summary>
    public static int? TabBeside(Vector2 at) => at.Y < 30 || at.Y >= 210 ? null : at.X < 0 ? -1 : at.X >= 320 ? 1 : null;

    /// <summary>Presses A through the host: what a click on a row or a choice comes to once the cursor is on it.</summary>
    public static void Accept() => Press(MenuAction.Accept);

    /// <summary>
    /// Which of a column of laid-out choices is under a point: each reaches down to the next one's top, the last to the bottom of
    /// its bounds, all within their bounds' sides.
    /// </summary>
    public static int? BlockAt(IReadOnlyList<TextBlock> blocks, Vector2 at)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            var bottom = i + 1 < blocks.Count ? blocks[i + 1].Y : Math.Max(block.Bounds.Bottom, block.Y + 1);
            if (at.Y >= block.Y && at.Y < bottom && at.X >= block.Bounds.Left && at.X < block.Bounds.Right)
                return i;
        }
        return null;
    }
}
