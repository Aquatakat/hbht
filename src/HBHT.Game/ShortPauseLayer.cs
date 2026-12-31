using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Game;

/// <summary>
/// The short pause over what it holds (<see cref="ShortPause"/>): the menu used for it (docs/systems/menus.md#the-title-and-the-short-pause), which darkens the world, and in that the System tab's menus
/// (<see cref="SystemMenusView"/>). Over the cinematic's layer, so it shows over a cinematic too. The session steps it; this draws what each tick left (<see cref="Draw"/>).
/// </summary>
public partial class ShortPauseLayer : CanvasLayer
{
    private readonly UiScreen _screen = new() { ForwardsMouse = true };
    private readonly MenuView _frame;
    private readonly SystemMenusView _system;
    private readonly MenusOver _over;

    public ShortPauseLayer(PluginSet plugins, ButtonPrompts prompts)
    {
        Name = "Short pause";
        // Over the cinematic's layer, as the title's is: it never shows with the title.
        Layer = PauseMenuView.MenuLayer + 2;
        Visible = false;
        _screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_screen);
        _frame = new MenuView(plugins, ShortPauseModel.None, prompts: prompts);
        _frame.PutAloneOn(_screen);
        _system = new SystemMenusView(plugins, prompts);
        _frame.Host("system", _system.Tab);
        _over = new MenusOver(plugins, _screen, _frame, prompts);
    }

    /// <summary>The UI screen it's drawn on.</summary>
    public UiScreen Screen => _screen;

    /// <summary>Draws the short pause the session holds, or hides it once it has closed.</summary>
    public void Draw(ShortPause? pause)
    {
        if (((ShortPauseModel)_frame.Model).Pause != pause)
            _frame.Model = pause is null ? ShortPauseModel.None : new ShortPauseModel(pause);
        Visible = pause is not null;
        Redraw();
    }

    /// <summary>Has it be as another style has it.</summary>
    public void Restyle(MenuStyleRecord style, UiFilter filter)
    {
        _screen.Filter = filter;
        _over.Restyle(style);
    }

    /// <summary>Draws again at once what a press changed.</summary>
    public void Redraw()
    {
        var pause = ((ShortPauseModel)_frame.Model).Pause;
        _system.Show(pause?.Menu);
        _over.Opacity = (pause?.Alpha ?? 255) / 255f;
        _over.Show(pause?.Menu.Popup);
    }
}
