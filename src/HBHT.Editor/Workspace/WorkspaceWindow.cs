using Godot;

namespace HBHT.Editor;

/// <summary>A window torn off the main one, with tabs of its own. It's a window like any other, for another monitor, and the main one's keys work in it.</summary>
public partial class WorkspaceWindow : Window
{
    private readonly Workspace _workspace;
    private readonly LayoutWindow _layout;
    private ModeEnum _mode;

    public WorkspaceWindow(Workspace workspace, LayoutWindow layout)
    {
        (_workspace, _layout) = (workspace, layout);
        Visible = false;
        // Neither over the main window nor minimised with it.
        Transient = false;
        MinSize = new Vector2I(320, 240);
        Host.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "top", "right", "bottom" })
            Host.AddThemeConstantOverride("margin_" + side, 4);
        AddChild(Host);
        FocusEntered += () => _workspace.Use(_layout);
        CloseRequested += () => Callable.From(() => _workspace.CloseWindow(_layout)).CallDeferred();
    }

    /// <summary>Where its tabs go.</summary>
    public MarginContainer Host { get; } = new();

    /// <summary>Puts it at a place, moved onto a screen if it's on none.</summary>
    public void Place(Rect2I place)
    {
        InitialPosition = WindowInitialPosition.Absolute;
        var screen = Enumerable.Range(0, DisplayServer.GetScreenCount()).Select(DisplayServer.ScreenGetUsableRect).MaxBy(s => s.Intersection(place).Area);
        if (screen.Area > 0)
        {
            place.Size = place.Size.Min(screen.Size);
            place.Position = place.Position.Clamp(screen.Position, screen.End - place.Size);
        }
        (Position, Size) = (place.Position, place.Size);
    }

    public override void _Ready()
    {
        // Each window waiting for the screen in turn would slow the others, the main one's pace being enough.
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled, GetWindowId());
        AddChild(new Keys(this));
    }

    public override void _Process(double delta)
    {
        if (Mode == _mode)
            return;
        _mode = Mode;
        _workspace.SightChanged();
    }

    /// <summary>What hears of the window's input: a window's own nodes do, not the window.</summary>
    private sealed partial class Keys(WorkspaceWindow window) : Node
    {
        public override void _Input(InputEvent e)
        {
            if (window._workspace.TakeInput(e, window))
                window.SetInputAsHandled();
        }

        public override void _ShortcutInput(InputEvent e)
        {
            if (e is not InputEventKey { Pressed: true } key)
                return;
            window._workspace.PressKey(key, window._layout);
        }
    }
}
