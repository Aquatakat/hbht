using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>How closely the menu is looked at, and where (docs/systems/editor.md#editing-a-menu-by-sight): the wheel goes nearer to what's under the pointer, but over a list that it turns only with Ctrl, and the middle button drags it about.</summary>
public partial class MenuPreview
{
    /// <summary>The furthest off it's looked at from, against as large as fits.</summary>
    private const float Furthest = 0.5f;

    // How many pixels a unit is at the nearest, from where its units are drawn, and how much bare room is left at an edge, for its handles.
    private const float Nearest = 64, Units = 12, Bare = 24;

    private static readonly Color UnitLine = new(1, 1, 1, 0.1f);

    // What of the screen is in the middle of this control, from 0 to 1 each way.
    private Vector2 _middle = new(0.5f, 0.5f);
    private bool _isPanning;

    /// <summary>What's taken hold of on it, where it can be changed.</summary>
    internal MenuHandles? Hand { get; set; }

    /// <summary>How near it's looked at from: 1 is as large as fits.</summary>
    public float Nearness { get; private set; } = 1;

    /// <summary>It's looked at from elsewhere, or the pointer is over another unit, which <see cref="Pointed"/> has.</summary>
    public event Action? Looked;

    /// <summary>The unit under the pointer, or null with it elsewhere.</summary>
    public Vector2I? Pointed { get; private set; }

    /// <summary>How many of this control's pixels one of the menu's units is.</summary>
    public float PixelsAUnit => Screen.ScreenRect.Size.Y / Screen.CanvasSize.Y;

    private void ListenToLooks()
    {
        Resized += Look;
        _over.FocusMode = FocusModeEnum.Click;
        _over.MouseExited += () =>
        {
            Pointed = null;
            Looked?.Invoke();
        };
        _over.FocusExited += () => Hand?.LeaveKeys();
    }

    /// <summary>Whether the keys go to it.</summary>
    internal bool HasKeys => _over.HasFocus();

    /// <summary>Whether a key that was pressed over it was for something.</summary>
    internal Func<InputEventKey, bool>? KeyPressed { get; set; }

    /// <summary>Gives it the keys, so that the arrows move what's picked.</summary>
    internal void TakeKeys() => _over.GrabFocus();

    internal CursorShape Pointer
    {
        set => _over.MouseDefaultCursorShape = value;
    }

    internal void Redraw() => _over.QueueRedraw();

    /// <summary>Looks from nearer, or with less than 1 from further off, with what's at a point of this control staying there.</summary>
    public void LookNearer(float by, Vector2 here)
    {
        var fitted = Screen.FittedRect;
        if (fitted.Size.X <= 0 || fitted.Size.Y <= 0)
            return;
        var rect = Screen.ScreenRect;
        var at = (here - rect.Position) / rect.Size;
        var most = Math.Max(2, Nearest * Screen.CanvasSize.Y / fitted.Size.Y);
        var nearness = Math.Clamp(Nearness * by, Furthest, most);
        // As large as fits is stopped at on the way past.
        if ((Nearness - 1) * (nearness - 1) < 0 || Math.Abs(nearness - 1) < 0.01f)
            nearness = 1;
        Nearness = nearness;
        _middle = at + (Size / 2 - here) / (fitted.Size * Nearness);
        Look();
    }

    /// <summary>Looks at all of it.</summary>
    public void LookAtAll()
    {
        (Nearness, _middle) = (1, new(0.5f, 0.5f));
        Look();
    }

    /// <summary>Looks at an element as closely as it's all in sight, with some of what's round it.</summary>
    public void LookAt(string element)
    {
        if (Places.FirstOrDefault(p => p.Element == element) is not { Box: var box })
            return;
        var fitted = Screen.FittedRect;
        var (canvas, size) = ((Vector2)Screen.CanvasSize, new Vector2(Math.Max(box.Right - box.Left, 1), Math.Max(box.Bottom - box.Top, 1)));
        var fits = Size * 0.6f / (size / canvas * fitted.Size);
        Nearness = Math.Clamp(Math.Min(fits.X, fits.Y), 1, Math.Max(2, Nearest / 2 * canvas.Y / fitted.Size.Y));
        _middle = new Vector2(box.Left + box.Right, box.Top + box.Bottom) / 2 / canvas;
        Look();
    }

    private void Look()
    {
        if (Nearness == 1)
        {
            (Screen.Placed, ClipContents, _middle) = (null, false, new(0.5f, 0.5f));
        }
        else
        {
            var size = Screen.FittedRect.Size * Nearness;
            var from = Size / 2 - _middle * size;
            from = new(Kept(from.X, size.X, Size.X), Kept(from.Y, size.Y, Size.Y));
            if (size.X > 0 && size.Y > 0)
                _middle = (Size / 2 - from) / size;
            (Screen.Placed, ClipContents) = (new Rect2(from, size), true);
        }
        _over.QueueRedraw();
        Looked?.Invoke();

        // One that's smaller than there's room for is in the middle, and a larger one goes to its edges and no further.
        static float Kept(float from, float size, float room) => size <= room ? (room - size) / 2 : Math.Clamp(from, room - size - Bare, Bare);
    }

    /// <summary>Whether there's a list that the wheel turns at a point of this control's. One with all its rows in sight, or while something's held, turns nowhere, so the wheel looks closer there as it does elsewhere.</summary>
    private bool TurnsAt(Vector2 here) => _view is not null && Hand?.IsBusy != true && OnMenu(here) is var at && _view.Menu.HasMoreAt(at.X, at.Y);

    /// <summary>Whether an event was for looking elsewhere.</summary>
    private bool Looks(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel when wheel.CtrlPressed || !TurnsAt(wheel.Position):
                LookNearer(wheel.ButtonIndex == MouseButton.WheelUp ? 1.25f : 0.8f, wheel.Position);
                return true;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle or MouseButton.Right } button:
                _isPanning = button.Pressed;
                return true;
            case InputEventMouseMotion motion:
                Point(motion.Position);
                if (!_isPanning)
                    return false;
                Pan(motion.Relative);
                return true;
            default:
                return false;
        }
    }

    internal void Pan(Vector2 by)
    {
        if (Nearness == 1)
            return;
        _middle -= by / (Screen.FittedRect.Size * Nearness);
        Look();
    }

    private void Point(Vector2 here)
    {
        var at = (Vector2I)OnMenu(here).Floor();
        if (Pointed == at)
            return;
        Pointed = at;
        Looked?.Invoke();
    }

    /// <summary>A point of this control's on the menu, in its units.</summary>
    internal Vector2 On(Vector2 here) => OnMenu(here);

    /// <summary>Picks what's under a point of this control's, as a click there does.</summary>
    internal void Click(Vector2 here)
    {
        var at = OnMenu(here);
        Clicked?.Invoke(_picker.At(Places, at.X, at.Y, Picked));
    }

    /// <summary>What's shown, to change it from, or null where there's nothing.</summary>
    /// <param name="beneath">The menu as it is without the mod.</param>
    /// <param name="scrolled">Where its lists are, or null for where they're shown.</param>
    internal MenuSight? See(MenuRecord? beneath, IReadOnlyList<MenuScrolled>? scrolled = null) =>
        _shown is { } shown && _view is not null ? new(shown.Plugins, shown.Menu, beneath, shown.Style, _view.Menu.Told, (Screen.CanvasSize.X, Screen.CanvasSize.Y), Prompts, scrolled ?? _view.Menu.ScrolledTo()) : null;

    /// <summary>Where its lists are.</summary>
    /// <param name="row">The row that's to stay where it is, or −1.</param>
    internal IReadOnlyList<MenuScrolled> ScrolledTo(int row) => _view?.Menu.ScrolledTo(row) ?? [];

    /// <summary>Which of the made-up values it shows, whose change is one of where things are.</summary>
    internal int Version => _shown?.Sample.Version ?? 0;

    /// <summary>Shows the menu as it would be, until it's shown by its record again.</summary>
    /// <param name="scrolled">Where its lists are to be, or null for where they are.</param>
    internal void Try(MenuRecord menu, IReadOnlyList<MenuScrolled>? scrolled = null)
    {
        _view?.Reshape(menu, scrolled);
        Tell();
    }

    /// <summary>The menu as it's shown now, which may be on its way to being changed.</summary>
    internal MenuRecord? Shown => _view?.Menu.Menu;

    /// <summary>Holds what moves by itself while something's held.</summary>
    internal bool IsStill
    {
        set
        {
            if (_shown is not { } shown)
                return;
            if (value)
                _wasHeld ??= shown.Sample.IsHeld;
            shown.Sample.IsHeld = value || _wasHeld == true;
            if (!value)
                _wasHeld = null;
        }
    }

    private bool? _wasHeld;

    /// <summary>A line for each unit, once they're large enough to be told apart.</summary>
    private void DrawUnits()
    {
        if (_view is null || !CanPick || PixelsAUnit < Units)
            return;
        var (from, to) = (OnMenu(Vector2.Zero).Floor().Max(Vector2.Zero), OnMenu(Size).Ceil().Min(Screen.CanvasSize));
        for (var x = from.X; x <= to.X; x++)
            _over.DrawLine(Here(new(x, from.Y)), Here(new(x, to.Y)), UnitLine);
        for (var y = from.Y; y <= to.Y; y++)
            _over.DrawLine(Here(new(from.X, y)), Here(new(to.X, y)), UnitLine);
    }
}
