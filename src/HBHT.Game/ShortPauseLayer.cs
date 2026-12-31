using HBHT.Core.Controls;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Game;

/// <summary>
/// The short pause over what it holds (<see cref="ShortPause"/>): the world darkened as the pause menu darkens it, and over it the title's
/// menu, the System tab's list on its feathered black box (<see cref="SystemTabView"/> in the title's style), in the original's
/// 320 × 240 frame at the centre of a UI screen of its own. Over the cinematic's layer, so it shows over a cinematic too. The session
/// steps it; this draws what each tick left (<see cref="Draw"/>).
/// </summary>
public partial class ShortPauseLayer : CanvasLayer
{
    private readonly UiScreen _screen = new() { ForwardsMouse = true };
    private readonly ColorRect _darkness = new() { Name = "Darkness", Color = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly PluginSet _plugins;
    private readonly Control _views = new() { Name = "Views", MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly MenusOver _over;
    private SystemTabView? _view;
    private ShortPause? _shown;

    public ShortPauseLayer(PluginSet plugins, ButtonPrompts? prompts = null)
    {
        _plugins = plugins;
        Name = "Short pause";
        // Over the cinematic's layer, as the title's is: it never shows with the title.
        Layer = PauseMenuView.MenuLayer + 2;
        Visible = false;
        _darkness.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_darkness);
        _screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_screen);
        _views.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _over = new MenusOver(plugins, _screen, _views, prompts);
    }

    /// <summary>The UI screen it's drawn on, whose lines and filter the game sets.</summary>
    public UiScreen Screen => _screen;

    /// <summary>Draws the short pause the session holds, or hides it once it has closed: a new one gets a view of its own.</summary>
    public void Draw(ShortPause? pause)
    {
        if (pause is null)
        {
            if (_shown is not null)
                Hide();
            return;
        }
        if (!ReferenceEquals(pause, _shown))
        {
            _view?.QueueFree();
            _view = new SystemTabView(_plugins, pause.Menu);
            _views.AddChild(_view);
            _shown = pause;
        }
        Visible = true;
        _darkness.Color = new Color(0, 0, 0, 1 - pause.Tint / 255f);
        // The list and its box fade out as it leaves, the world brightening under them.
        _view!.Modulate = new Color(1, 1, 1, pause.Alpha / 255f);
        _view!.QueueRedraw();
        _over.Opacity = pause.Alpha / 255f;
        _over.Show(pause.Menu.Popup);
    }

    /// <summary>Shows its popups as another style has them, once the screen is as that and the settings have it.</summary>
    public void Restyle(MenuStyleRecord style) => _over.Restyle(style);

    /// <summary>Draws again at once what a press changed.</summary>
    public void Redraw()
    {
        _view?.QueueRedraw();
        _over.Show(_shown?.Menu.Popup);
    }

    private new void Hide()
    {
        Visible = false;
        _view?.QueueFree();
        _view = null;
        _shown = null;
        _over.Show(null);
    }
}
