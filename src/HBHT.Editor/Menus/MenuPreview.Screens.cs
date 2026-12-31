using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Views;
using Godot;

namespace HBHT.Editor;

/// <content>The menus on the game's own screens in one, such as the pause menu's tabs: each as the game uses it, over made-up values of its own, for what's in it to be seen and picked, and its menu opened from there.</content>
public partial class MenuPreview
{
    private readonly List<(string Screen, MenuTab Tab, MenuView View, MenuSample Sample)> _screens = [];

    /// <summary>Puts a menu on each of the screens that the menu has, where the game has one there that's a record. The rest are blank paper.</summary>
    private void PutScreens(PluginSet plugins, MenuRecord menu, MenuSample sample)
    {
        foreach (var screen in MenuModels.ScreensOf(menu.Kind))
        {
            if (MenuSituations.On(sample, screen) is not { } with)
                continue;
            var made = with.Make(plugins);
            var view = new MenuView(plugins, made, keepsPlaces: true, prompts: Prompts);
            if (view.Menu.Menu is null)
            {
                view.Free();
                continue;
            }
            var tab = new MenuTab(null, (view, _ => null)) { Name = screen, Veiled = veil => made.Veil = veil };
            _screens.Add((screen, tab, view, made));
            _view!.Host(screen, tab);
        }
    }

    private void StepScreens()
    {
        foreach (var (_, _, view, sample) in _screens)
            sample.Step(view.Menu.IsFading);
    }

    /// <summary>What's on the screens, as places of the menu that has them: <c>system.items</c>, after the element that a screen is in.</summary>
    private IEnumerable<MenuPlace> PlacesOnScreens()
    {
        foreach (var (screen, tab, view, _) in _screens)
        {
            if (HolderOf(screen) is not { } holder || !view.IsVisibleInTree() || tab.GetParent() is not Control frame)
                continue;
            var toMenu = _view!.GetGlobalTransform().AffineInverse();
            var (its, cut) = (toMenu * view.GetGlobalTransform(), toMenu * frame.GetGlobalTransform() * new Rect2(Vector2.Zero, frame.Size));
            foreach (var place in view.Places)
            {
                if (place.On(holder, its.Origin.X, its.Origin.Y, its.Scale.X, new MenuRect(cut.Position.X, cut.Position.Y, cut.End.X, cut.End.Y)) is { } seen)
                    yield return seen;
            }
        }
    }

    private string? HolderOf(string screen) => _shown?.Menu.Elements.FirstOrDefault(e => e.Value.Screen?.Show == screen).Key;

    /// <summary>The menu that's on the screen in an element of the one that's shown, or null.</summary>
    public MenuRecord? MenuOn(string element) =>
        _shown?.Menu.Elements.GetValueOrDefault(element)?.Screen is { } its ? _screens.Find(s => s.Screen == its.Show).View?.Menu.Menu : null;

    /// <summary>What's called <c>system.items</c> or, in a part of that menu's, <c>system.card.title</c>: the menu that has it, what it's called there and the element of this menu's that it's all in. Null for anything else.</summary>
    public (MenuRecord Menu, string Element, string Holder)? OnScreen(string name)
    {
        if (name.IndexOf('.') is not (> 0 and var dot) || _shown is not { Plugins: var plugins } || MenuOn(name[..dot]) is not { } menu)
            return null;
        var (holder, rest) = (name[..dot], name[(dot + 1)..]);
        return menu.Elements.ContainsKey(rest) ? (menu, rest, holder) : MenuParts.Within(plugins, menu, rest) is var (part, element, _) ? (part, element, holder) : null;
    }
}
