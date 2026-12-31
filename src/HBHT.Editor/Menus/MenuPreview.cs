using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Views;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A menu as the game draws it, by its own view, over made-up values (<see cref="MenuSample"/>), with an outline round the element that's picked. The pointer moves a list's cursor and the wheel turns one that scrolls, as they do
/// in the game, and a click picks an element (<see cref="MenuPicker"/>).
/// </summary>
public partial class MenuPreview : Control
{
    private static readonly Color Line = new(0.55f, 0.85f, 1), Under = new(0, 0, 0, 0.75f);

    private readonly Control _over = new() { MouseFilter = MouseFilterEnum.Stop };
    private readonly MenuPicker _picker = new();
    private readonly ControlBindings _controls = new();
    private MenuView? _view;
    private (PluginSet Plugins, MenuRecord Menu, MenuSample Sample, MenuStyleRecord Style)? _shown;
    private (int Version, Vector2I Size)? _told;
    // How many ticks there are at least between telling of what moves by itself.
    private const int Often = 15;
    private int _changes, _drawn, _toldAt;

    public MenuPreview()
    {
        Prompts = new(() => _controls);
        Screen.SetAnchorsPreset(LayoutPreset.FullRect);
        _over.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(Screen);
        AddChild(_over);
        _over.Draw += DrawPicked;
        _over.GuiInput += OnInput;
        ListenToLooks();
    }

    public UiScreen Screen { get; } = new() { IsEven = true, Backdrop = new Color(0.22f, 0.25f, 0.3f) };

    /// <summary>The element that's outlined, or null for none.</summary>
    public string? Picked
    {
        get;
        set
        {
            field = value;
            _over.QueueRedraw();
        }
    }

    /// <summary>Whose buttons the menu's texts show, by the game's own bindings.</summary>
    public ButtonPrompts Prompts { get; }

    /// <summary>Whether it stays as it is, for a picture of it on its way.</summary>
    public bool IsStopped { get; private set; }

    /// <summary>Whether a click picks an element.</summary>
    public bool CanPick { get; set; } = true;

    /// <summary>An element was clicked, or with null, somewhere there's none.</summary>
    public event Action<MenuPlace?>? Clicked;

    /// <summary>What's shown has come to be somewhere else, or something else is there.</summary>
    public event Action? Moved;

    /// <summary>Where every element is that's there.</summary>
    public IReadOnlyList<MenuPlace> Places => _view is null ? [] : _screens.Count == 0 ? _view.Places : [.. _view.Places, .. PlacesOnScreens()];

    /// <summary>Shows a menu, or with null, only the screen. One that's shown already goes on as it was.</summary>
    public void Show(PluginSet plugins, MenuRecord? menu, MenuSample? sample, MenuStyleRecord? style)
    {
        // One that has changed under it goes on where its lists were.
        var scrolled = _shown is { } last && last.Sample == sample && last.Menu.Id == menu?.Id ? _view?.Menu.ScrolledTo() : null;
        if (menu is null || sample is null || style is null)
        {
            Clear();
            _shown = null;
        }
        else if (_shown is not { } was || was.Plugins != plugins || was.Menu != menu || was.Sample != sample)
        {
            Clear();
            (_shown, IsStopped) = ((plugins, menu, sample, style), false);
            _view = new MenuView(plugins, sample, menu, style, keepsPlaces: true, Prompts);
            if (scrolled is not null)
                _view.Menu.ScrollTo(scrolled);
            _view.PutAloneOn(Screen);
            PutScreens(plugins, menu, sample);
        }
        else if (was.Style != style)
        {
            _shown = was with { Style = style };
            _view!.Restyle(style);
        }
        Tell();
    }

    private void Clear()
    {
        if (_view is null)
            return;
        _screens.Clear();
        Screen.Canvas.RemoveChild(_view);
        _view.QueueFree();
        _view = null;
    }

    /// <summary>It fades and pulses by the tick, as the game's do.</summary>
    public override void _PhysicsProcess(double delta)
    {
        if (_view is not null && !IsStopped)
        {
            _shown!.Value.Sample.Step(_view.Menu.IsFading);
            StepScreens();
        }
    }

    /// <summary>Has what comes up by itself have done so, as the minimap's pieces do in a second, for a picture.</summary>
    public void Settle() => Go(60);

    /// <summary>Has what's shown go on by so many ticks at once.</summary>
    /// <param name="isStill">Whether it's to stay there.</param>
    public void Go(int ticks, bool isStill = false)
    {
        if (_view is null)
            return;
        // What has changed starts from where it was, so that's laid out first.
        _view.Menu.Update();
        var sample = _shown!.Value.Sample;
        for (var i = 0; i < ticks; i++)
        {
            sample.Step(_view.Menu.IsFading);
            _view.Menu.Update();
            StepScreens();
        }
        IsStopped = isStill;
        // The view draws what it finds has moved, and that's done.
        _view.QueueRedraw();
        Tell();
    }

    /// <summary>How many ticks it has been shown for.</summary>
    public int Ticks => _shown?.Sample.Ticks ?? 0;

    public override void _Process(double delta)
    {
        if (_view is null)
            return;
        // What moves by itself does at every frame, which its outline follows, and what's said of it now and then.
        if (_told != Now || _view.Menu.Changes != _changes && _shown!.Value.Sample.Ticks - _toldAt >= Often)
            Tell();
        else if (_view.Menu.Changes != _drawn)
            _over.QueueRedraw();
        _drawn = _view.Menu.Changes;
    }

    private (int, Vector2I)? Now => _shown is { } shown ? (shown.Sample.Version, Screen.CanvasSize) : null;

    private void Tell()
    {
        _told = Now;
        (_changes, _toldAt) = (_view?.Menu.Changes ?? 0, _shown?.Sample.Ticks ?? 0);
        _over.QueueRedraw();
        Moved?.Invoke();
    }

    // ---- The mouse -------------------------------------------------------------------------------------------------------

    private void OnInput(InputEvent e)
    {
        if (_view is null)
            return;
        if (Plays(e))
        {
            _over.AcceptEvent();
            return;
        }
        if (Looks(e) || Hand?.Takes(e) == true || e is InputEventKey { Pressed: true } key && KeyPressed?.Invoke(key) == true)
        {
            _over.AcceptEvent();
            return;
        }
        if (e is not InputEventMouse mouse)
            return;
        var at = OnMenu(mouse.Position);
        if (e is InputEventMouseMotion && _view.RowAt(at) is { } row)
        {
            _shown!.Value.Sample.PointAt(row.List, row.Row);
        }
        else if (UiPointer.Wheel(e) is not 0 and var notches)
        {
            if (_view.Turn(at, notches, out _, out var carried))
            {
                if (carried is var (list, to))
                {
                    _view.Menu.Hold(list, to);
                    _shown!.Value.Sample.PointAt(list, to);
                }
                Tell();
            }
            _over.AcceptEvent();
        }
    }

    private Vector2 OnMenu(Vector2 here)
    {
        var rect = Screen.ScreenRect;
        return rect.Size.X <= 0 || rect.Size.Y <= 0 ? Vector2.Zero : (here - rect.Position) / rect.Size * (Vector2)Screen.CanvasSize;
    }

    /// <summary>Where a point of the menus' is, in this control.</summary>
    public Vector2 Here(Vector2 onMenu) => Screen.ScreenRect.Position + onMenu / (Vector2)Screen.CanvasSize * Screen.ScreenRect.Size;

    private void DrawPicked()
    {
        DrawUnits();
        var picked = Places.Where(p => p.Element == Picked).ToList();
        foreach (var place in picked)
        {
            // In the other rows, only what's in sight of it.
            if ((picked.Count > 1 && place.Row != Hand?.Row ? place.InSight : place.Box) is not { } box)
                continue;
            var from = Here(new Vector2(box.Left, box.Top));
            var rect = new Rect2(from, Here(new Vector2(box.Right, box.Bottom)) - from);
            // One as large as nothing is a dot, which is still to be seen.
            if (rect.Size.X < 1 || rect.Size.Y < 1)
                rect = rect.Grow(2);
            var line = place.IsSeen ? Line : Line with { A = 0.55f };
            _over.DrawRect(rect.Grow(1), Under, filled: false, width: 3);
            _over.DrawRect(rect.Grow(1), line, filled: false, width: 1);
        }
        Hand?.Draw(_over);
    }
}
