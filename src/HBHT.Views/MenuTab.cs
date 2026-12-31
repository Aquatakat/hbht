using HBHT.Core.Ui;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// One of the game's own screens in a menu (<see cref="MenuView.Host"/>), made of menus that are records, one over another: a tab of the pause menu, with those that take its place, such as the Theatre's
/// (docs/systems/menus.md#screens). What it's in cuts it off, fades it and moves it, and it has the mouse for the last of them that's up, before what's under them.
/// </summary>
/// <remarks>Its menus are drawn on the screen of the menu that it's in, so one that's native has all of that be. A menu of another height is as large on it as on a screen of its own.</remarks>
public sealed partial class MenuTab : Control, IPauseTab
{
    private readonly Control? _under;
    private (MenuView View, Func<string, Pointed?> Rows)[] _menus;
    private readonly Mouse _mouse;
    private bool _isShowing = true;

    /// <param name="under">A view that isn't a record yet, which the menus are over, or null.</param>
    /// <param name="menus">The menus, the first of them under the rest, and what a tape calls the rows of each one's lists, or null for a list that the mouse has no cursor to put on.</param>
    public MenuTab(Control? under, params (MenuView View, Func<string, Pointed?> Rows)[] menus)
    {
        (_under, _menus, MouseFilter) = (under, menus, MouseFilterEnum.Ignore);
        if (under is not null)
            AddChild(under);
        foreach (var (view, _) in menus)
        {
            view.SetAnchorsPreset(LayoutPreset.TopLeft);
            AddChild(view);
        }
        AddChild(_mouse = new Mouse(this) { MouseFilter = MouseFilterEnum.Ignore });
    }

    /// <summary>What the wheel does in a menu, where the pointer is on no list that it turns, before it turns the one that the cursor moves in. Null for nothing. Whether it did anything.</summary>
    public Func<MenuView, int, bool>? Wheel { get; init; }

    /// <summary>Puts another menu over one of them, in its screen as they are, and to be shown in its place.</summary>
    public void Add(MenuView view, MenuView over)
    {
        var at = Array.FindIndex(_menus, m => m.View == over);
        (view.Screen, view.IsInOne) = (over.Screen, over.IsInOne);
        view.SetAnchorsPreset(LayoutPreset.TopLeft);
        _menus = [.. _menus[..(at + 1)], (view, _menus[at].Rows), .. _menus[(at + 1)..]];
        over.AddSibling(view);
        Fit();
    }

    /// <summary>Whether any of its menus is drawn at the window's own pixels.</summary>
    internal bool IsNative => _menus.Any(m => m.View.IsNative);

    /// <summary>The screen that it's drawn on.</summary>
    internal UiScreen? Screen
    {
        set
        {
            foreach (var (view, _) in _menus)
                view.Screen = value;
        }
    }

    /// <summary>Whether it's in what's being faded as one picture (<see cref="MenuView.IsInOne"/>).</summary>
    internal bool IsInOne
    {
        set
        {
            foreach (var (view, _) in _menus)
                view.IsInOne = value;
        }
    }

    /// <summary>How many of its own pixels the whole screen that it's on is tall.</summary>
    internal float Lines
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            Fit();
        }
    } = UiScreen.Height;

    public float Veil
    {
        set
        {
            (_under as IPauseTab)?.Veil = value;
            Veiled?.Invoke(value);
        }
    }

    /// <summary>Told how far it's veiled, for what its menus show to know.</summary>
    public Action<float>? Veiled { private get; init; }

    public void Activate(bool showing)
    {
        _isShowing = showing;
        (_under as IPauseTab)?.Activate(showing);
        Catch();
    }

    /// <summary>Has the mouse go to its menus or past them, once one has come up or gone.</summary>
    public void Catch() => _mouse.MouseFilter = _isShowing && Up is not null ? MouseFilterEnum.Pass : MouseFilterEnum.Ignore;

    internal void Restyle(MenuStyleRecord picked)
    {
        foreach (var (view, _) in _menus)
            view.Restyle(picked);
        Fit();
    }

    private (MenuView View, Func<string, Pointed?> Rows)? Up
    {
        get
        {
            for (var i = _menus.Length - 1; i >= 0; i--)
            {
                if (_menus[i].View is { Visible: true, Model.Shown: true })
                    return _menus[i];
            }
            return null;
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            Fit();
    }

    private void Fit()
    {
        _mouse?.Size = Size;
        _under?.Size = Size;
        foreach (var (view, _) in _menus ?? [])
        {
            var times = Lines / view.Menu.Height;
            (view.Scale, view.Size) = (new Vector2(times, times), (Size / times).Round());
        }
    }

    private void Take(InputEventMouse mouse, Control on)
    {
        if (Up is not var (view, rows))
            return;
        var at = (InputEventMouse)mouse.Duplicate();
        at.Position = view.Screen!.ToWindow(on.GetGlobalTransform() * mouse.Position);
        var pointer = MenuPointer.For(view, rows);
        if (pointer.Take(view, at) || UiPointer.Wheel(at) is not 0 and var notches && (Wheel?.Invoke(view, notches) == true || pointer.TurnUsed(view, notches)))
            on.AcceptEvent();
    }

    /// <summary>What takes the mouse, over all of them. What the menu that's up has no use for goes on to what the screen is in, and not to what's under it.</summary>
    private sealed partial class Mouse(MenuTab tab) : Control
    {
        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouse mouse)
                tab.Take(mouse, this);
        }
    }
}
