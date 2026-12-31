using HBHT.Core.Controls;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// The popups over what they come up in, on a screen that takes the mouse: the pause menu, the title, the short pause and the editor's windows (docs/systems/menus.md#popups-over-a-menu-with-the-mouse).
/// It has the mouse before what's under it while one is up, and says what comes of it through <see cref="UiPointer"/>.
/// </summary>
/// <remarks>It draws nothing, and stays on the screen it's given whatever screens the popups are on, as only that one takes the mouse.</remarks>
public sealed partial class MenusOver : Control
{
    private readonly PopupMenus _popups;
    private readonly UiLayers _layers;
    private readonly UiScreen _screen;

    /// <param name="screen">The screen that what's under them is on, already in what it's drawn in.</param>
    /// <param name="under">All of what's under them, which may be a menu that has the screen to itself (<see cref="MenuView.PutAloneOn"/>).</param>
    public MenusOver(PluginSet plugins, UiScreen screen, Control under, ButtonPrompts? prompts = null)
    {
        (_screen, Name, MouseFilter) = (screen, "Menus over", MouseFilterEnum.Ignore);
        SetAnchorsPreset(LayoutPreset.FullRect);
        _popups = new PopupMenus(plugins, prompts);
        _layers = new UiLayers(screen);
        foreach (var layer in new[] { under, _popups.Leaving, _popups.Up })
            _layers.Add(layer);
        screen.GetParent().AddChild(_layers);
        // Over whichever of them share it, which are put in their places under it.
        screen.Canvas.AddChild(this);
    }

    /// <summary>Shows the popup that's up now, or none.</summary>
    public void Show(IPopup? popup)
    {
        _popups.Show(popup);
        // What isn't taken goes on to what the screen is in, as from any view on it.
        MouseFilter = IsUp ? MouseFilterEnum.Pass : MouseFilterEnum.Ignore;
    }

    private bool IsUp => _popups.Popup is { IsClosed: false };

    /// <summary>How solid the popups are, as what they're over comes and goes.</summary>
    public float Opacity
    {
        set => _popups.Leaving.Modulate = _popups.Up.Modulate = new Color(1, 1, 1, value);
    }

    /// <summary>Shows them as another style has them, once the screen is as that and the settings have it.</summary>
    public void Restyle(MenuStyleRecord style) => _layers.Restyle(style);

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouse mouse || !IsUp)
            return;
        // On whatever screen the popup is, a point of the window is the same.
        var at = (InputEventMouse)mouse.Duplicate();
        at.Position = _screen.ToWindow(mouse.Position);
        if (MenuPointer.For(_popups.Up, _ => Pointed.Choice).Take(_popups.Up, at))
            AcceptEvent();
        else if (UiPointer.Wheel(@event) is not 0 and var notches && _popups.Stepped(notches) is { } answer)
        {
            UiPointer.Point(Pointed.Choice, answer);
            AcceptEvent();
        }
    }
}
