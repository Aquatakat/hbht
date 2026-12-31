using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Views;
using Godot;

namespace HBHT.Game;

/// <summary>
/// The page of a book, a sign that's a picture or the help menu over the world, by the menu that's used for it (docs/systems/menus.md#books-and-help), which darkens the world itself. The session makes and steps the page
/// (<see cref="Core.GameSession.Backdrop"/>), and it's drawn until that has gone.
/// </summary>
/// <remarks>
/// The game is paused while it shows, and the world goes on being drawn under it, so the window's size redraws it. The original draws the world on behind its opaque page, which covers its whole 320 × 240 frame; the port has the frame
/// in the middle of the screen, so the world shows at either side on a wider one.
/// </remarks>
public partial class BackdropLayer : CanvasLayer
{
    private readonly UiScreen _screen = new();

    public BackdropLayer(PluginSet plugins, ButtonPrompts? prompts = null)
    {
        (Name, Layer, Visible) = ("Backdrop", PauseMenuView.MenuLayer, false);
        _screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _screen.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(_screen);
        View = new MenuView(plugins, BackdropModel.None, prompts: prompts);
        View.PutAloneOn(_screen);
    }

    /// <summary>The menu, for the mouse.</summary>
    public MenuView View { get; }

    /// <summary>The UI screen it's on.</summary>
    public UiScreen Screen => _screen;

    /// <summary>Has it be as another style has it.</summary>
    public void Restyle(MenuStyleRecord style, UiFilter filter)
    {
        _screen.Filter = filter;
        View.Restyle(style);
    }

    /// <summary>Shows the session's page, or none.</summary>
    public void Show(BackdropPage? page)
    {
        Visible = page is not null;
        if (((BackdropModel)View.Model).Page != page)
            View.Model = page is null ? BackdropModel.None : new BackdropModel(page);
    }
}
