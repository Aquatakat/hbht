using HBHT.Core.Menus;
using HBHT.Plugins.Records;
using HBHT.Views;
using Godot;

namespace HBHT.Editor;

/// <content>The menu worked by the mouse, as in the game but that there's no game: what it'd be asked for is said.</content>
public partial class MenuPreview
{
    /// <summary>Whether a click is the menu's, rather than one that picks an element.</summary>
    public bool IsPlayed
    {
        get;
        set
        {
            field = value;
            _view?.Menu.Point(null);
        }
    }

    /// <summary>Something was pressed that the game would be asked for: the command and its number.</summary>
    public event Action<string, int>? Asked;

    /// <summary>What's wrong with the menu's own Lua, or null.</summary>
    public string? LuaProblem => _view?.Menu.LuaProblem;

    private bool Plays(InputEvent e)
    {
        if (!IsPlayed || e is not InputEventMouse mouse)
            return false;
        var at = OnMenu(mouse.Position);
        if (e is InputEventMouseMotion)
        {
            _view!.Menu.Point((at.X, at.Y));
            return false;
        }
        if (!UiPointer.Clicked(e))
            return false;
        Press(at);
        return true;
    }

    /// <summary>Presses a point of the menu.</summary>
    internal void Press(Vector2 at)
    {
        if (_view?.PressAt(at) is not { } press)
            return;
        if (press.List is { } list)
            _shown!.Value.Sample.PointAt(list, press.Row);
        if (!_view.Menu.TakePress(press))
            Asked?.Invoke(press.Command, press.Number);
        Tell();
    }

    /// <summary>What the menu's own Lua asks for, prints and stops at goes to the page.</summary>
    internal void Tie(Action<string> say, Func<Core.Settings> settings, HBHT.Plugins.PluginSet plugins)
    {
        Prompts.Ties.Ask = (_, command, number) => Asked?.Invoke(command, number);
        (Prompts.Ties.Print, Prompts.Ties.Warn) = (text => say($"It prints: {text}"), say);
        // Those of the mods' own have their buttons too.
        _controls.Offer(ModSettings.For(plugins).Controls);
        Prompts.Ties.Switches = new PlayerSwitches(plugins, settings);
    }
}
