using HBHT.Core.Controls;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// The menus that are records over the views that aren't yet, on a screen that takes the mouse: the pause menu's, the title's, the short pause's and the editor's windows (docs/systems/menus.md#over-the-views-that-arent-records).
/// Any of them are its pages, such as the Theatre's, with the popups over them all. It has the mouse before what's under it while one is up, and says what comes of it through <see cref="UiPointer"/>.
/// </summary>
/// <remarks>It draws nothing, and stays on the screen it's given whatever screens the menus are on, as only that one takes the mouse.</remarks>
public sealed partial class MenusOver : Control
{
    private readonly PopupMenus _popups;
    private readonly (MenuView View, Pointed Rows)[] _pages;
    private readonly UiLayers _layers;
    private readonly UiScreen _screen;

    /// <param name="screen">The screen that what's under them is on, already in what it's drawn in.</param>
    /// <param name="under">All of what's under them.</param>
    /// <param name="pages">The menus under the popups, in order, and what a tape calls their rows.</param>
    public MenusOver(PluginSet plugins, UiScreen screen, Control under, ButtonPrompts? prompts = null, params (MenuView View, Pointed Rows)[] pages)
    {
        (_screen, _pages, Name, MouseFilter) = (screen, pages, "Menus over", MouseFilterEnum.Ignore);
        SetAnchorsPreset(LayoutPreset.FullRect);
        _popups = new PopupMenus(plugins, prompts);
        _layers = new UiLayers(screen);
        foreach (var layer in (Control[])[under, .. pages.Select(p => p.View), _popups.Leaving, _popups.Up])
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
        MouseFilter = MenuUp is null ? MouseFilterEnum.Ignore : MouseFilterEnum.Pass;
    }

    /// <summary>How solid the popups are, as what they're over comes and goes.</summary>
    public float Opacity
    {
        set => _popups.Leaving.Modulate = _popups.Up.Modulate = new Color(1, 1, 1, value);
    }

    /// <summary>Shows them as another style has them, once the screen is as that and the settings have it.</summary>
    public void Restyle(MenuStyleRecord style) => _layers.Restyle(style);

    /// <summary>The menu that the mouse is for, the popup before a page, and what a tape calls its rows.</summary>
    private (MenuView View, Pointed Rows)? MenuUp
    {
        get
        {
            if (_popups.Popup is { IsClosed: false })
                return (_popups.Up, Pointed.Choice);
            foreach (var page in _pages)
            {
                if (page.View is { Visible: true, Model.Shown: true })
                    return page;
            }
            return null;
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouse mouse || MenuUp is not var (view, rows))
            return;
        // On whatever screen the menu is, a point of the window is the same.
        var at = (InputEventMouse)mouse.Duplicate();
        at.Position = _screen.ToWindow(mouse.Position);
        var pointer = new MenuPointer((_, row) => UiPointer.Point(rows, row), (command, number) => UiPointer.Ask(view.Model.Kind, command, number), UiPointer.Accept);
        if (pointer.Take(view, at))
            AcceptEvent();
        else if (view == _popups.Up && UiPointer.Wheel(@event) is not 0 and var notches && _popups.Stepped(notches) is { } answer)
        {
            UiPointer.Point(rows, answer);
            AcceptEvent();
        }
    }
}
