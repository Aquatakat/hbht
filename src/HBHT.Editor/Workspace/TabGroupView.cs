using Godot;

namespace HBHT.Editor;

/// <summary>A <see cref="TabGroup"/> drawn: its row of tabs over what the one in front shows. It tells <see cref="Workspace"/> what's done to the tabs, and changes none itself.</summary>
public partial class TabGroupView : VBoxContainer
{
    // How far a pressed tab goes before it's dragged.
    private const float DragStart = 10;

    private readonly Workspace _workspace;
    private readonly TabBar _bar = new()
    {
        ClipTabs = true, MaxTabWidth = 230, SelectWithRmb = true, CloseWithMiddleMouse = true, TabCloseDisplayPolicy = TabBar.CloseButtonDisplayPolicy.ShowActiveOnly,
        FocusMode = FocusModeEnum.Click,
    };
    // No container, so that a page with much in it doesn't push its group, or the window, larger than there's room for.
    private readonly Control _place = new() { SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true };
    private readonly Label _empty = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 1, 1, 0.75f) };
    private readonly ColorRect _shade = new() { Color = new Color(0.4f, 0.65f, 1, 0.3f), Visible = false, MouseFilter = MouseFilterEnum.Ignore, TopLevel = true, ZIndex = 10 };
    private IReadOnlyList<LayoutTab> _tabs = [];
    private bool _filling;
    private (LayoutTab Tab, Vector2 At)? _pressed;
    private bool _dragging;

    public TabGroupView(Workspace workspace, TabGroup group)
    {
        (_workspace, Group) = (workspace, group);
        (SizeFlagsHorizontal, SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
        CustomMinimumSize = new Vector2(160, 120);
        ClipContents = true;
        AddThemeConstantOverride("separation", 4);
        _empty.SetAnchorsPreset(LayoutPreset.FullRect);
        _place.AddChild(_empty);
        AddChild(_bar);
        AddChild(_place);
        AddChild(_shade);
        // With the keys, or a click.
        _bar.TabChanged += at =>
        {
            if (!_filling && at >= 0 && at < _tabs.Count)
                Later(_tabs[(int)at], _workspace.Front);
        };
        _bar.TabClosePressed += at => Later(_tabs[(int)at], tab => _workspace.Close([tab]));
        _bar.TabRmbClicked += at => Later(_tabs[(int)at], tab => _workspace.ShowMenu(tab, this));
        _bar.GuiInput += OnBarInput;
    }

    public TabGroup Group { get; }

    // What's done to a tab may take its group away, which can't be while the row of tabs is telling of it.
    private static void Later(LayoutTab tab, Action<LayoutTab> act) => Callable.From(() => act(tab)).CallDeferred();

    /// <summary>Shows the group's tabs as they are now, and what the one in front shows.</summary>
    /// <param name="empty">What to say with none.</param>
    public void Show(Func<LayoutTab, (string Title, string Tooltip)> name, RecordTab? front, bool isActive, string empty)
    {
        _filling = true;
        _tabs = [.. Group.Tabs];
        _bar.Visible = _tabs.Count > 0;
        while (_bar.TabCount > _tabs.Count)
            _bar.RemoveTab(_bar.TabCount - 1);
        for (var i = 0; i < _tabs.Count; i++)
        {
            if (i == _bar.TabCount)
                _bar.AddTab();
            var (title, tooltip) = name(_tabs[i]);
            if (_bar.GetTabTitle(i) != title)
                _bar.SetTabTitle(i, title);
            _bar.SetTabTooltip(i, _tabs[i].IsKept ? tooltip : $"{tooltip}\nThe next record opens here. Double-click to keep it.");
            _bar.SetTabIcon(i, _tabs[i].IsKept ? null : Icons.Passing);
        }
        if (Group.Front is { } tab)
        {
            _bar.CurrentTab = Group.Tabs.ToList().IndexOf(tab);
            _bar.EnsureTabVisible(_bar.CurrentTab);
        }
        _filling = false;
        _bar.Modulate = isActive ? Colors.White : new Color(1, 1, 1, 0.55f);

        if (front is not null && front.GetParent() != _place)
        {
            Detach(front);
            front.Visible = false;
            _place.AddChild(front);
            front.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }
        foreach (var view in _place.GetChildren().OfType<RecordTab>().Where(v => v != front))
            view.Visible = false;
        if (front is not null)
            front.Visible = true;
        _empty.Text = empty;
        _empty.Visible = front is null;
    }

    /// <summary>
    /// Takes a control out of where it is, to go elsewhere, perhaps in another window. What it has told a screen reader of was the old window's, which Godot's text box doesn't
    /// let go of by itself.
    /// </summary>
    public static void Detach(Control control)
    {
        if (control.GetParent() is not { } parent)
            return;
        control.PropagateNotification((int)NotificationAccessibilityInvalidate);
        parent.RemoveChild(control);
    }

    private void OnBarInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press when _bar.GetTabIdxAtPoint(press.Position) is >= 0 and var at:
                _pressed = (_tabs[at], press.Position);
                if (press.DoubleClick)
                    Later(_tabs[at], _workspace.Keep);
                break;
            case InputEventMouseMotion motion when _pressed is var (tab, from) && (motion.ButtonMask & MouseButtonMask.Left) != 0:
                if (!_dragging && motion.Position.DistanceTo(from) < DragStart)
                    break;
                // The row goes on hearing of the mouse until its button's up, wherever it goes.
                _dragging = true;
                _workspace.Drag(tab, OnScreen(motion.Position));
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } release:
                if (_dragging && _pressed is var (dropped, _))
                {
                    var at = OnScreen(release.Position);
                    Later(dropped, tab => _workspace.Drop(tab, at));
                }
                (_pressed, _dragging) = (null, false);
                break;
        }
    }

    /// <summary>Lets go of a tab that's being dragged, leaving it where it was.</summary>
    public void StopDragging() => (_pressed, _dragging) = (null, false);

    private Vector2 OnScreen(Vector2 inBar) => _bar.GetScreenPosition() + inBar;

    /// <summary>What dropping a tab at a point in its window would do here, or null where the point isn't in the group.</summary>
    public DropSpot? SpotAt(Vector2 inWindow)
    {
        if (!GetGlobalRect().HasPoint(inWindow))
            return null;
        var bar = _bar.Visible ? _bar.Size.Y : 0;
        var tabs = Enumerable.Range(0, _bar.TabCount).Select(i => (i, Rect: _bar.GetTabRect(i))).Where(t => t.Rect.Size.X > 0 && t.i >= _bar.GetTabOffset()).ToList();
        return DropSpot.Of(inWindow - GlobalPosition, Size, bar, tabs);
    }

    /// <summary>Shades where a tab would go, or with null nothing.</summary>
    public void Shade(DropSpot? spot)
    {
        _shade.Visible = spot is not null;
        if (spot is null)
            return;
        _shade.Position = GlobalPosition + spot.Shade.Position;
        _shade.Size = spot.Shade.Size;
    }
}
