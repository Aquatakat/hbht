using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Views;

/// <summary>
/// The menus of mods' own that are up, and those that are fading out, a view of each, over one another in the order the core has them (docs/systems/menus.md#a-menu-of-a-mods-own).
/// </summary>
/// <param name="layers">What they're drawn among, under <paramref name="under"/>.</param>
/// <param name="game">What the trek HUD's model has of the game, which such a menu can show as well.</param>
public sealed class CustomMenuViews(PluginSet plugins, UiLayers layers, Godot.Control under, IMenuModel game, ButtonPrompts? prompts = null)
{
    private readonly List<(CustomMenu Menu, MenuView View)> _views = [];
    private MenuStyleRecord? _style;

    /// <summary>The view of the one that's on top, which the pointer goes to, or null.</summary>
    public MenuView? Top => _views.LastOrDefault(v => !v.Menu.IsClosed).View;

    public bool Visible
    {
        get;
        set
        {
            field = value;
            foreach (var (_, view) in _views)
                view.Visible = value;
        }
    } = true;

    /// <summary>The style that one that comes up next is in. Those that are up already are the layers' to restyle.</summary>
    public void Restyle(MenuStyleRecord style) => _style = style;

    /// <summary>Has a view for each that the core has.</summary>
    public void Show(CustomMenus menus)
    {
        for (var i = _views.Count - 1; i >= 0; i--)
        {
            var (menu, view) = _views[i];
            if (Has(menus.Up, menu) || Has(menus.Leaving, menu) && !(menu.IsClosed && view.Menu is { Opacity: <= 0, IsFading: false }))
                continue;
            _views.RemoveAt(i);
            layers.Remove(view);
            view.QueueFree();
        }
        for (var i = 0; i < menus.Up.Count; i++)
        {
            var menu = menus.Up[i];
            if (_views.Exists(v => v.Menu == menu))
                continue;
            var view = new MenuView(plugins, new CustomModel(menu, game), menu.Record, _style, prompts: prompts) { Visible = Visible };
            view.Name = $"{menu.Record.Id.Key} {menu.GetHashCode()}";
            _views.Add((menu, view));
            layers.Insert(view, under);
        }
    }

    private static bool Has(IReadOnlyList<CustomMenu> menus, CustomMenu menu)
    {
        for (var i = 0; i < menus.Count; i++)
        {
            if (menus[i] == menu)
                return true;
        }
        return false;
    }
}
