using System.Text.RegularExpressions;

namespace HBHT.Plugins;

/// <summary>
/// What a menu's text calls the game's controls, <c>{button.use}</c>, and what a menu look calls the buttons they're bound to, <c>pad.a</c> (docs/systems/menus.md#buttons-in-a-text).
/// </summary>
public static partial class MenuButtonNames
{
    /// <summary>What a name in a text starts with where it's a control's button.</summary>
    public const string Prefix = "button.";

    /// <summary>The controls that a text can show the button of, with what they're called. They're the core's <c>GameControls</c>, which a test holds these to.</summary>
    public static readonly IReadOnlyList<(string Id, string Label)> Actions =
    [
        ("move", "Move"), ("camera", "Camera"), ("camera_hold", "Camera Hold"), ("camera_left", "Camera Left"), ("camera_right", "Camera Right"), ("walk", "Walk"), ("sneak", "Sneak"), ("use", "Use"),
        ("portraits", "Portraits"), ("pause", "Menu"),
        ("menu_cursor", "Move Cursor"), ("menu_accept", "Accept"), ("menu_back", "Back"), ("menu_close", "Close Menu"), ("menu_details", "Details"), ("menu_appraise", "Appraise"),
        ("menu_member_left", "Next Member"), ("menu_member_right", "Previous Member"), ("menu_tab_previous", "Previous Tab"), ("menu_tab_next", "Next Tab"),
        ("menu_member_1", "Member 1"), ("menu_member_2", "Member 2"), ("menu_member_3", "Member 3"), ("menu_member_4", "Member 4"),
        ("battle_target", "Target"), ("battle_attack", "Attack"), ("battle_cancel", "Cancel"), ("battle_skip", "Skip Turn"), ("battle_spells", "Spell Menu"), ("battle_items", "Item Menu"),
        ("battle_ranged_left", "Ranged Left"), ("battle_ranged_right", "Ranged Right"), ("battle_pause", "Pause"),
    ];

    /// <summary>A controller's buttons, sticks and pushes of those, by the Xbox controller's names.</summary>
    public static readonly IReadOnlyList<string> Pad =
    [
        "pad.a", "pad.b", "pad.x", "pad.y", "pad.lb", "pad.rb", "pad.lt", "pad.rt", "pad.ls", "pad.rs", "pad.start", "pad.view", "pad.guide", "pad.left_stick", "pad.right_stick", "pad.dpad",
        "pad.dpad_up", "pad.dpad_down", "pad.dpad_left", "pad.dpad_right", "pad.left_stick_up", "pad.left_stick_down", "pad.left_stick_left", "pad.left_stick_right",
        "pad.right_stick_up", "pad.right_stick_down", "pad.right_stick_left", "pad.right_stick_right",
    ];

    /// <summary>The mouse's buttons, its wheel, and moving it.</summary>
    public static readonly IReadOnlyList<string> Mouse = ["mouse.left", "mouse.right", "mouse.middle", "mouse.x1", "mouse.x2", "mouse.wheel_up", "mouse.wheel_down", "mouse.move"];

    /// <summary>The control that a name in a text shows the button of, or null for a name that isn't for one.</summary>
    public static string? ActionOf(string name) => name.StartsWith(Prefix, StringComparison.Ordinal) ? name[Prefix.Length..] : null;

    public static string? LabelOf(string action)
    {
        foreach (var (id, label) in Actions)
        {
            if (id == action)
                return label;
        }
        return null;
    }

    /// <summary>What's wrong with a button's name, or null. A key is by whatever name it has, as there's no list of every keyboard's.</summary>
    public static string? Problem(string button) => Pad.Contains(button) || Mouse.Contains(button) || Key().IsMatch(button) ? null
        : button.StartsWith("pad.", StringComparison.Ordinal) ? $"No button of a controller is called {button}.{Forms.TypedPath.Likely(button, Pad)}"
        : button.StartsWith("mouse.", StringComparison.Ordinal) ? $"No button of a mouse is called {button}.{Forms.TypedPath.Likely(button, Mouse)}"
        : $"\"{button}\" is no button: it's one such as pad.a, mouse.left or key.e, all in small letters.";

    [GeneratedRegex("^key\\.[a-z0-9]+$")]
    private static partial Regex Key();
}
